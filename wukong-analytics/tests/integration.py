"""End-to-end checks against a built Windows application. Synthetic save bytes only."""
import argparse
from contextlib import closing
from hashlib import md5, sha256
import json
import os
from pathlib import Path
import sqlite3
import struct
import subprocess
import tempfile
import time


def varint(value):
    result = bytearray()
    while value >= 128:
        result.append((value & 127) | 128)
        value >>= 7
    result.append(value)
    return bytes(result)


def field(number, value):
    if isinstance(value, int):
        return varint(number << 3) + varint(value)
    if isinstance(value, float):
        return varint(number << 3 | 5) + struct.pack("<f", value)
    return varint(number << 3 | 2) + varint(len(value)) + value


def save(level, timestamp, *, protocol=14, archive=b"A", duration=660.5, inventory=b"", spells=b"", actor=b"", ecs=b"", challenge=b""):
    bag = field(1, field(1, 1) + field(2, 10000 - level))
    bag += inventory
    progress = field(1, 50) + field(7, level * 1000) + spells
    cs = field(1, field(4, level)) + field(2, bag) + field(3, field(2, progress) + actor)
    role = field(1, cs + challenge) + field(2, field(1, field(1, field(2, duration))))
    key = bytes.fromhex("7b5cda913efcda37")
    cipher = bytes(b ^ key[i % 8] for i, b in enumerate(field(1, role) + ecs))
    digest = md5(cipher + b"lhx2tkh6lj1wj8jmrgs3k1xb2brusehx").hexdigest().encode()
    header = field(1, digest) + field(5, timestamp) + field(7, protocol) + field(8, 1) + field(9, archive) + field(11, 23831)
    return field(1, header) + field(2, cipher)


def main():
    args = argparse.ArgumentParser()
    args.add_argument("dotnet")
    args.add_argument("dll")
    options = args.parse_args()
    app = [options.dotnet, options.dll]
    with tempfile.TemporaryDirectory() as directory:
        root = Path(directory)
        account = root / "存档" / "account"
        account.mkdir(parents=True)
        out = root / "output"
        slot = account / "ArchiveSaveFile.1.sav"
        first = save(20, 2200)
        slot.write_bytes(first)
        key = sha256(str(slot).upper().encode()).hexdigest().upper()
        digest = sha256(first).hexdigest().upper()
        out.mkdir()
        report = out / f"{key}-{digest}.json"
        report.write_text('{"parse":{"status":"unsupported","parserVersion":"placeholder-1"}}')
        scan = ["--path", str(account.parent), "--once"]
        def run(*flags):
            return subprocess.run([*app, "--output", str(out), *flags], capture_output=True,
                                  encoding="utf-8", check=True, timeout=15).stdout
        def history():
            return json.loads(run("--history"))
        run(*scan)
        run(*scan)
        assert len(history()) == 1 and json.loads(report.read_text())["parse"]["status"] == "decoded"
        assert slot.read_bytes() == first and history()[0]["stats"]["unspentSparks"] is None
        first_details = json.loads(report.read_text())["parse"]["details"]
        assert all(first_details[k] is None for k in ["items", "equipment", "spellIds", "meditationIds"])
        # Opening an existing v1/v2 database must still yield only one historical point per save.
        with closing(sqlite3.connect(out / "history.sqlite3")) as db:
            current = db.execute("SELECT * FROM snapshots").fetchone()
            for version in ("wegame-slot-1", "wegame-slot-2", "wegame-slot-3", "wegame-slot-4", "wegame-slot-5", "wegame-slot-6", "wegame-slot-7"):
                db.execute("INSERT INTO snapshots VALUES(?,?,?,?,?)", (*current[:2], version, *current[3:]))
            db.commit()
        assert len(history()) == 1
        original_json = report.read_bytes()
        report.unlink()
        run(*scan)
        assert report.read_bytes() == original_json
        print("PASS JSON recovery from SQLite")
        print("PASS initial scan, read-only source, upgrade, persistent dedup")
        # The startup scan has completed before writes; allow <30 s so fallback cannot mask watcher failures.
        log_path = root / "watch.jsonl"
        with log_path.open("wb") as log:
            watch = subprocess.Popen([*app, "--output", str(out), "--path", str(account.parent)], stderr=log)
            try:
                def wait(predicate):
                    deadline = time.monotonic() + 7
                    while time.monotonic() < deadline:
                        if watch.poll() is not None:
                            raise AssertionError(log_path.read_text())
                        if predicate():
                            return
                        time.sleep(.08)
                    raise AssertionError(log_path.read_text())
                wait(lambda: '"started"' in log_path.read_text())
                time.sleep(1.6)
                second = save(22, 2300, duration=686.5)
                with slot.open("wb") as stream:
                    stream.write(second[:9]); stream.flush()
                    time.sleep(.15)
                    stream.write(second[9:])
                wait(lambda: len(history()) == 2)
                delta = history()[-1]["sincePrevious"]
                assert delta == {"level": 2, "will": -2, "totalExperience": 2000, "playTimeSeconds": 26}
                tmp = slot.with_suffix(".writing")
                tmp.write_bytes(save(10, 1100))
                os.replace(tmp, slot)
                wait(lambda: len(history()) == 3)
                assert [entry["stats"]["level"] for entry in history()] == [10, 20, 22]
                assert history()[1]["sincePrevious"]["level"] == 10
                with closing(sqlite3.connect(out / "history.sqlite3")) as db:
                    assert db.execute("SELECT COUNT(DISTINCT sha256) FROM snapshots").fetchone()[0] == 3
                print("PASS live chunked write, debounce, atomic rename, out-of-order history, deltas")
            finally:
                watch.terminate()
                watch.wait(timeout=5)
        # Damaged saves, unmapped file types, unsupported protocol and new role in the same slot.
        broken = bytearray(first)
        broken[-1] ^= 1
        for name, data in [("ArchiveSaveFile.1.sav", broken), ("ArchiveSaveFile.2.sav", b"\x0a\xff"),
                           ("ArchiveSaveFile.3.sav", save(30, 1200, protocol=15)),
                           ("ShareArchiveSaveFile.sav", b"not a slot")]:
            (account / name).write_bytes(data)
        run(*scan)
        assert len(history()) == 3
        with closing(sqlite3.connect(out / "history.sqlite3")) as db:
            counts = dict(db.execute("SELECT status, count(DISTINCT source_key || sha256) FROM snapshots GROUP BY status"))
            assert counts == {"decoded": 3, "invalid": 2, "unsupported": 2}, counts
        slot.write_bytes(save(1, 2500, archive=b"B"))
        run("--file", str(slot))
        assert len(history()) == 4
        assert next(x for x in history() if x["stats"]["level"] == 1)["sincePrevious"] is None
        print("PASS checksum mismatch, truncated protobuf, unknown protocol, shared file, new character")
        assert "灵蕴" in run("--summary")
        print("PASS Chinese summary")
        slot.write_bytes(save(30, 2800, inventory=field(2, field(1, 3202) + field(2, 0)),
                              spells=field(3, varint(5101)) + field(3, 5201)))
        run("--file", str(slot))
        payload = next(json.loads(p.read_text()) for p in out.glob("*.json")
                       if json.loads(p.read_text())["sha256"].lower() == sha256(slot.read_bytes()).hexdigest())
        details = payload["parse"]["details"]
        assert details["items"] == [{"id": 3202, "carried": 0, "stored": None}]
        assert details["spellIds"] == [5101, 5201]
        checklist = payload["parse"]["checklist"]
        assert checklist["artsTotal"] == {"found": 2, "total": 17}
        assert checklist["collections"]["法宝"] is None
        assert checklist["collections"]["种子"] == {"found": 0, "total": 12}
        assert checklist["chapterMeditations"] == [None] * 6
        assert checklist["collectionTotal"] is None and details["extended"]["deaths"] is None
        # A malformed shrine list must not suppress a verified death count or other role fields.
        death = field(1, field(5, field(1, 0)))
        broken_points = field(2, field(3, field(2, 42)))
        slot.write_bytes(save(30, 2900, actor=field(3, 1), ecs=field(6, death + broken_points)))
        run("--file", str(slot))
        verified = next(j["parse"] for f in out.glob("*.json") if (j := json.loads(f.read_bytes()))["sha256"].lower() == sha256(slot.read_bytes()).hexdigest())
        assert verified["status"] == "decoded"
        assert verified["details"]["extended"]["deaths"] == 0 and verified["details"]["extended"]["journey"] == 1
        assert verified["details"]["extended"]["rebirthPoints"] is None and verified["details"]["warnings"]
        assert verified["details"]["extended"]["refights"] is None and verified["details"]["extended"]["continuousFights"] is None
        battle = field(2, field(1, 49.5) + field(8, field(1, 12.0)))
        refight_records = b"".join(field(4, field(2, field(1, seconds) + field(2, difficulty)))
                                   for difficulty, seconds in [(1, 11.0), (2, 12.0), (3, 13.0)])
        boss = field(1, 7) + refight_records + field(4, battle) + field(6, field(1, 3) + field(2, 8))
        group = field(1, 4) + field(2, 1) + field(4, field(2, field(1, 49.5) + field(2, 99)))
        modes = field(1, field(1, boss)) + field(2, field(1, group))
        slot.write_bytes(save(30, 2910, challenge=field(17, modes)))
        run("--file", str(slot))
        extra = next(j["parse"]["details"]["extended"] for f in out.glob("*.json") if (j := json.loads(f.read_bytes()))["sha256"].lower() == sha256(slot.read_bytes()).hexdigest())
        assert extra["refights"][0]["counts"] == [{"difficulty": 3, "count": 8}]
        assert extra["continuousFights"][0]["passed"] and extra["continuousFights"][0]["best"][0]["seconds"] == 49.5
        assert extra["continuousFights"][0]["best"][0]["damageTaken"] is None
        assert extra["continuousFights"][0]["best"][0]["difficulty"] is None
        assert [record["difficulty"] for record in extra["refights"][0]["best"]] == [1, 2, 3, None]
        print("PASS explicit zero, missing fields, packed and unpacked spell lists, history upgrades, refight difficulty")


if __name__ == "__main__":
    main()


