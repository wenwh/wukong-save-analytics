using System.Runtime.InteropServices;
using System.Text.Json;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Wukong;

internal record Snapshot(string Source, string Sha256, DateTimeOffset CapturedAt, Result Parse);
internal record HistoryParse(ArchiveHeader? Header, Statistics? Stats);
internal record HistorySnapshot(string Source, string Sha256, DateTimeOffset CapturedAt, HistoryParse Parse);
internal record Change(long Level, long? Will, long? TotalExperience, double? PlayTimeSeconds);
internal record HistoryEntry(string File, string SlotKey, string? ArchiveKey, string Sha256, DateTimeOffset? Saved, DateTimeOffset CapturedAt, Statistics Stats, Change? SincePrevious)
{
    internal string? SourcePath { get; init; }
}

internal sealed class HistoryStore : IDisposable
{
    private IntPtr db;
    public const string FileName = "history.sqlite3";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public HistoryStore(string directory, bool readOnly = false)
    {
        var path = Path.Combine(directory, FileName);
        try
        {
            Check(Sql.Open(path, out db, readOnly ? 1 : 6, IntPtr.Zero)); // READONLY or READWRITE | CREATE
            Check(Sql.BusyTimeout(db, 5000));
            if (!readOnly) Execute("""
                CREATE TABLE IF NOT EXISTS snapshots (
                    source_key TEXT NOT NULL, sha256 TEXT NOT NULL, parser TEXT NOT NULL,
                    status TEXT NOT NULL, payload TEXT NOT NULL,
                    PRIMARY KEY(source_key, sha256, parser))
                """);
            if (!readOnly) Execute("""
                CREATE TABLE IF NOT EXISTS map_backups (
                    origin TEXT NOT NULL, file TEXT NOT NULL COLLATE NOCASE, hash TEXT NOT NULL,
                    parser TEXT NOT NULL, archive TEXT NOT NULL, payload TEXT NOT NULL,
                    PRIMARY KEY(origin,file,hash,parser))
                """);
        }
        catch { Dispose(); throw; }
    }

    public string? Find(string sourceKey, string hash) =>
        Rows("SELECT payload FROM snapshots WHERE source_key=? AND sha256=? AND parser=?", sourceKey, hash, SlotParser.Version).SingleOrDefault();

    public bool HasMapBackup(string origin, string file, string hash) =>
        Rows("SELECT 1 FROM map_backups WHERE origin=? AND file=? AND hash=? AND parser=?", origin,file,hash,SlotParser.Version).Any();

    public void AddMapBackup(string origin, string file, string hash, Result result) =>
        Execute("INSERT OR IGNORE INTO map_backups VALUES(?,?,?,?,?,?)", origin, file, hash, SlotParser.Version,
            result.Header?.ArchiveKey ?? "", JsonSerializer.Serialize(JourneyMap.From(result), Json));

    public IEnumerable<JourneyMap> BackupMaps(string? origin, string file, string? archive)
    {
        if (origin == null || archive == null ||
            !Rows("SELECT name FROM sqlite_master WHERE type='table' AND name='map_backups'").Any()) yield break;
        foreach (var json in Rows("""
            SELECT old.payload FROM map_backups old WHERE origin=? AND file=? AND archive=?
            AND parser IN ('wegame-slot-5','wegame-slot-6','wegame-slot-7',?) AND NOT EXISTS (
                SELECT 1 FROM map_backups newer WHERE newer.origin=old.origin AND newer.file=old.file
                AND newer.hash=old.hash AND newer.parser IN ('wegame-slot-6','wegame-slot-7',?) AND newer.parser>old.parser)
            """, origin, file, archive, SlotParser.Version, SlotParser.Version))
            if (JsonSerializer.Deserialize<JourneyMap>(json, Json) is { } map) yield return map;
    }

    public Result? ReadDetails(string sourceKey, string hash)
    {
        var json = Rows("""
            SELECT payload FROM snapshots WHERE source_key=? AND sha256=? AND status='decoded'
            AND parser IN ('wegame-slot-1','wegame-slot-2','wegame-slot-3','wegame-slot-4','wegame-slot-5','wegame-slot-6','wegame-slot-7',?) ORDER BY parser DESC LIMIT 1
            """, sourceKey, hash, SlotParser.Version).SingleOrDefault();
        var parsed = json == null ? null : JsonSerializer.Deserialize<Snapshot>(json, Json)?.Parse;
        if (parsed?.Details is not { } old || parsed.ParserVersion != "wegame-slot-2") return parsed;
        // Version 2 represented omitted amounts as zero. Only the original file can disambiguate them.
        return parsed with { Details = old with
        {
            Items = old.Items is { Length: > 0 } items ? items.Select(i => i with
                { Carried = i.Carried == 0 ? null : i.Carried, Stored = i.Stored == 0 ? null : i.Stored }).ToArray() : null,
            Talents = old.Talents is { Length: > 0 } talents ? talents.Select(t => t with
                { Rank = t.Rank == 0 ? null : t.Rank }).ToArray() : null,
            Equipment = old.Equipment is { Length: > 0 } ? old.Equipment : null,
            MeditationIds = old.MeditationIds is { Length: > 0 } ? old.MeditationIds : null,
            ChapterTimes = old.ChapterTimes is { Length: > 0 } ? old.ChapterTimes : null,
            LevelTimes = old.LevelTimes is { Length: > 0 } ? old.LevelTimes : null
        }};
    }

    public void Add(string sourceKey, Snapshot snapshot) =>
        Execute("INSERT INTO snapshots VALUES(?,?,?,?,?) ON CONFLICT(source_key,sha256,parser) DO NOTHING",
            sourceKey, snapshot.Sha256, snapshot.Parse.ParserVersion, snapshot.Parse.Status, JsonSerializer.Serialize(snapshot, Json));

    public IEnumerable<HistoryEntry> History(string? root = null)
    {
        var records = Rows("""
            SELECT old.payload FROM snapshots old
            WHERE old.status='decoded' AND old.parser IN ('wegame-slot-1','wegame-slot-2','wegame-slot-3','wegame-slot-4','wegame-slot-5','wegame-slot-6','wegame-slot-7',?) AND NOT EXISTS (
                SELECT 1 FROM snapshots newer WHERE newer.source_key=old.source_key AND newer.sha256=old.sha256
                AND newer.parser IN ('wegame-slot-2','wegame-slot-3','wegame-slot-4','wegame-slot-5','wegame-slot-6','wegame-slot-7',?) AND newer.parser>old.parser AND newer.status='decoded')
            """, SlotParser.Version, SlotParser.Version)
            .Select(json => JsonSerializer.Deserialize<HistorySnapshot>(json, Json) ?? throw new InvalidDataException("Empty history entry."));
        if (root != null)
        {
            var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            records = records.Where(s => s.Source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        var groups = records.GroupBy(s => (Source: s.Source.ToUpperInvariant(), Archive: s.Parse.Header?.ArchiveKey))
            .OrderBy(g => g.Key.Source, StringComparer.Ordinal).ThenBy(g => g.Key.Archive, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var timestamps = group.ToLookup(s => s.Parse.Header?.Saved);
            HistorySnapshot? previous = null;
            foreach (var row in group.OrderBy(s => s.Parse.Header?.Saved).ThenBy(s => s.CapturedAt).ThenBy(s => s.Sha256))
            {
                var stats = row.Parse.Stats!;
                var old = previous?.Parse.Stats;
                var saved = row.Parse.Header?.Saved;
                // Do not infer an ordering for missing or tied game timestamps.
                var priorDate = previous?.Parse.Header?.Saved;
                var delta = old != null && group.Key.Archive != null && priorDate < saved &&
                    timestamps[priorDate].Count() == 1 && timestamps[saved].Count() == 1
                    ? new Change(stats.Level - old.Level, stats.Will - old.Will,
                        stats.TotalExperience - old.TotalExperience, stats.PlayTimeSeconds - old.PlayTimeSeconds)
                    : null;
                yield return new(Path.GetFileName(row.Source), App.SourceKey(row.Source), group.Key.Archive, row.Sha256,
                    saved, row.CapturedAt, stats, delta) { SourcePath = row.Source };
                previous = row;
            }
        }
    }

    private void Execute(string sql, params string[] values)
    {
        foreach (var _ in Rows(sql, values)) { }
    }

    private IEnumerable<string> Rows(string sql, params string[] values)
    {
        Check(Sql.Prepare(db, sql, -1, out var statement, IntPtr.Zero));
        try
        {
            for (int i = 0; i < values.Length; i++)
                Check(Sql.Bind(statement, i + 1, values[i], -1, new IntPtr(-1)));
            int rc;
            while ((rc = Sql.Step(statement)) == 100)
                yield return Marshal.PtrToStringUTF8(Sql.Column(statement, 0)) ?? "";
            if (rc != 101) Check(rc);
        }
        finally { Sql.FinalizeStatement(statement); }
    }

    private void Check(int rc)
    {
        if (rc != 0) throw new IOException(db == IntPtr.Zero ? $"SQLite error {rc}." : Marshal.PtrToStringUTF8(Sql.Error(db)));
    }

    public void Dispose()
    {
        if (db != IntPtr.Zero) { Sql.Close(db); db = IntPtr.Zero; }
    }

    private static class Sql
    {
        private const string Dll = "winsqlite3.dll";
        [DllImport(Dll, EntryPoint = "sqlite3_open_v2", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll, EntryPoint = "sqlite3_close", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Close(IntPtr db);
        [DllImport(Dll, EntryPoint = "sqlite3_busy_timeout", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int BusyTimeout(IntPtr db, int ms);
        [DllImport(Dll, EntryPoint = "sqlite3_prepare_v2", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Prepare(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll, EntryPoint = "sqlite3_bind_text", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Bind(IntPtr stmt, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int length, IntPtr destructor);
        [DllImport(Dll, EntryPoint = "sqlite3_step", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Step(IntPtr stmt);
        [DllImport(Dll, EntryPoint = "sqlite3_column_text", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr Column(IntPtr stmt, int index);
        [DllImport(Dll, EntryPoint = "sqlite3_finalize", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int FinalizeStatement(IntPtr stmt);
        [DllImport(Dll, EntryPoint = "sqlite3_errmsg", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr Error(IntPtr db);
    }
}




