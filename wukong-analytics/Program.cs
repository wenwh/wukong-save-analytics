using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Wukong;

return await App.Run(args);

internal static class App
{
    private static readonly ISaveParser Parser = new SlotParser();
    private static readonly EnumerationOptions ScanOptions = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
    };

    internal static string SourceKey(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));

    internal static void Log(string kind, object data) =>
        Console.Error.WriteLine(JsonSerializer.Serialize(new { time = DateTimeOffset.UtcNow, kind, data }));

    public static async Task<int> Run(string[] args)
    {
        try
        {
            string? root = null, file = null;
            string output = "results";
            bool once = false, history = false, summary = false;
            for (int i = 0; i < args.Length; i++)
            {
                string Value()
                {
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--") || string.IsNullOrWhiteSpace(args[i + 1]))
                        throw new ArgumentException($"Missing value for {args[i]}.");
                    return args[++i];
                }
                switch (args[i])
                {
                    case "--path": root = Value(); break;
                    case "--file": file = Path.GetFullPath(Value()); once = true; break;
                    case "--output": output = Value(); break;
                    case "--once": once = true; break;
                    case "--history": history = true; break;
                    case "--summary": summary = true; break;
                    case "--version":
                        Console.WriteLine(AppVersion.Current);
                        return 0;
                    case "--help":
                        Console.WriteLine("Wukong.Analytics [--path SAVES | --file SLOT.sav] [--once] [--output DIR]\nWukong.Analytics --history | --summary [--output DIR]\nWukong.Analytics --version");
                        return 0;
                    default: throw new ArgumentException("Unknown option: " + args[i]);
                }
            }
            output = Path.GetFullPath(output);
            if (history || summary)
            {
                if (root != null || once || (history && summary)) throw new ArgumentException("Choose one report mode with --output.");
                using var reader = new HistoryStore(output, readOnly: true);
                if (summary) PrintSummary(reader.History());
                else Console.WriteLine(JsonSerializer.Serialize(reader.History(), HistoryStore.Json));
                return 0;
            }
            if (file != null)
            {
                if (root != null || !File.Exists(file) || !IsSave(file))
                    throw new ArgumentException("--file requires an existing .sav and cannot be combined with --path.");
                root = Path.GetDirectoryName(file)!;
            }
            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
            return await Capture(root ?? ConfiguredRoot(), file, output, once, stop.Token, null);
        }
        catch (OperationCanceledException) { return 0; }
        catch (Exception e) { Log("fatal", e.Message); return 1; }
    }

    internal static string ConfiguredRoot() => Environment.GetEnvironmentVariable("WUKONG_SAVE_PATH") ?? Discover();

    internal static async Task<int> Capture(string root, string? file, string output, bool once, CancellationToken ct,
        Action<string, string>? notify)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var relative = Path.GetRelativePath(root, output);
        if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar))
            throw new ArgumentException("Output must be outside the input directory.");
        if (HasLink(root) || HasLink(output)) throw new ArgumentException("Choose ordinary directories without junctions or symbolic links.");
        if (BackupRoot(root) is { } backups && (Path.GetFullPath(output).Equals(backups, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFullPath(output).StartsWith(backups + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("输出目录必须位于游戏备份目录之外。");
        Directory.CreateDirectory(output);
        using var store = new HistoryStore(output);
        return await Collect(root, file, output, once, store, ct, notify);
    }

    private static void PrintSummary(IEnumerable<HistoryEntry> history)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        bool empty = true;
        foreach (var group in history.GroupBy(e => (e.SlotKey, e.ArchiveKey)))
        {
            empty = false;
            var last = group.Last();
            var stats = last.Stats;
            var seconds = stats.PlayTimeSeconds is double duration ? Math.Floor(duration) : (double?)null;
            var time = seconds.HasValue ? $"{Math.Floor(seconds.Value / 3600):0} 小时 {Math.Floor(seconds.Value / 60) % 60:0} 分 {seconds.Value % 60:0} 秒" : "未知";
            var saved = last.Saved?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz") ?? "未知";
            Console.WriteLine($"{last.File}  ·  {last.SlotKey[..8]}  ·  {group.Count()} 份有效快照");
            Console.WriteLine($"最近保存 {saved}    等级 {stats.Level}    灵蕴 {stats.Will?.ToString("N0") ?? "未知"}    累计时长 {time}");
            Console.WriteLine($"本级经验 {stats.Experience?.ToString("N0") ?? "未知"}    累计经验 {stats.TotalExperience?.ToString("N0") ?? "未知"}");
            if (last.SincePrevious is Change change)
                Console.WriteLine($"较上一份：等级 {change.Level:+0;-0;0}，灵蕴 {Signed(change.Will)}，累计经验 {Signed(change.TotalExperience)}");
            Console.WriteLine();
        }
        if (empty) Console.WriteLine("尚无成功解码的角色快照。");
    }

    private static string Signed(long? value) => value?.ToString("+#,0;-#,0;0") ?? "未知";

    private static string Discover()
    {
        var candidates = DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => Path.Combine(d.RootDirectory.FullName,
            @"WeGameApps\rail_apps\BlackMythWukong(2002122)\b1\Saved\SaveGames")).Where(Directory.Exists).ToArray();
        return candidates.Length == 1 ? candidates[0]
            : throw new ArgumentException($"Found {candidates.Length} save directories. Supply --path.");
    }

    private static bool IsSave(string path) => Path.GetExtension(path).Equals(".sav", StringComparison.OrdinalIgnoreCase);
    internal static string? BackupRoot(string? path)
    {
        if (path == null) return null;
        var dir = new DirectoryInfo(path);
        if (!dir.Name.Equals("SaveGames", StringComparison.OrdinalIgnoreCase)) dir = dir.Parent;
        return dir?.Name.Equals("SaveGames", StringComparison.OrdinalIgnoreCase) == true && dir.Parent is { } parent
            ? Path.Combine(parent.FullName, "SaveGamesBackup") : null;
    }
    private static bool HasLink(string path)
    {
        for (var part = new FileInfo(path); part != null;)
        {
            if ((File.Exists(part.FullName) || Directory.Exists(part.FullName)) &&
                (File.GetAttributes(part.FullName) & FileAttributes.ReparsePoint) != 0) return true;
            part = part.Directory is DirectoryInfo parent ? new FileInfo(parent.FullName) : null;
        }
        return false;
    }

    private static async Task<int> Collect(string root, string? file, string output, bool once, HistoryStore store, CancellationToken ct, Action<string, string>? notify)
    {
        var pending = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var retries = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var processed = new Dictionary<string, (long Length, DateTime Modified)>(StringComparer.OrdinalIgnoreCase);
        var hadErrors = false;
        var backupRoot = file == null ? BackupRoot(root) : null;
        var backupStamps = new Dictionary<string, (long Length, DateTime Modified, long Observed)>(StringComparer.OrdinalIgnoreCase);
        long nextScan = Environment.TickCount64 + 30000;
        void Queue(string path) { if (IsSave(path)) pending[path] = Environment.TickCount64; }
        void Scan()
        {
            var paths = Directory.EnumerateFiles(root, "*.sav", ScanOptions);
            if (backupRoot != null && Directory.Exists(backupRoot) && !HasLink(backupRoot))
                paths = paths.Concat(Directory.EnumerateFiles(backupRoot, "ArchiveSaveFile.*.sav", ScanOptions));
            foreach (var path in paths)
            {
                var info = new FileInfo(path);
                if (!info.Exists) continue;
                if (processed.TryGetValue(path, out var stamp))
                {
                    if (info.Length == stamp.Length && info.LastWriteTimeUtc == stamp.Modified) continue;
                }
                if (backupRoot != null && path.StartsWith(backupRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    backupStamps[path] = (info.Length, info.LastWriteTimeUtc, Environment.TickCount64);
                pending.TryAdd(path, Environment.TickCount64);
            }
        }
        using var watcher = once ? null : new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        if (watcher != null)
        {
            watcher.Created += (_, e) => Queue(e.FullPath);
            watcher.Changed += (_, e) => Queue(e.FullPath);
            watcher.Renamed += (_, e) => Queue(e.FullPath);
            watcher.Error += (_, e) => { Log("watcher-error", e.GetException().Message); Interlocked.Exchange(ref nextScan, 0); };
            watcher.EnableRaisingEvents = true;
        }
        if (file == null) Scan(); else Queue(file);
        Log("started", new { root, output });
        notify?.Invoke("ready", root);
        while (!ct.IsCancellationRequested)
        {
            foreach (var pair in pending.ToArray().OrderBy(item => backupStamps.ContainsKey(item.Key)))
            {
                if (!once && Environment.TickCount64 - pair.Value < 750) continue;
                if (!((ICollection<KeyValuePair<string, long>>)pending).Remove(pair)) continue;
                try
                {
                    bool backup = backupStamps.TryGetValue(pair.Key, out var observed);
                    var stamp = await Process(pair.Key, output, store, ct, notify, backup ? backupRoot : null, observed);
                    if (stamp.HasValue) processed[pair.Key] = stamp.Value;
                    retries.Remove(pair.Key);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    notify?.Invoke("error", e.Message);
                    var attempts = retries.GetValueOrDefault(pair.Key) + 1;
                    retries[pair.Key] = attempts;
                    Log("read-or-output-error", new { path = pair.Key, error = e.Message, attempts });
                    if (attempts < 4 && File.Exists(pair.Key)) Queue(pair.Key);
                    else { hadErrors = true; processed.Remove(pair.Key); retries.Remove(pair.Key); }
                }
            }
            if (once && pending.IsEmpty) break;
            if (!once && Environment.TickCount64 >= Interlocked.Read(ref nextScan))
            {
                Interlocked.Exchange(ref nextScan, Environment.TickCount64 + 30000);
                Scan();
            }
            await Task.Delay(100, ct);
        }
        return hadErrors && once ? 1 : 0;
    }

    private static async Task<(long, DateTime)?> Process(string path, string output, HistoryStore store, CancellationToken ct,
        Action<string, string>? notify, string? backupRoot, (long Length, DateTime Modified, long Observed) observed)
    {
        var info = new FileInfo(path);
        if (!info.Exists || HasLink(path)) return null;
        var stamp = (info.Length, info.LastWriteTimeUtc);
        var wait = backupRoot != null && stamp == (observed.Length, observed.Modified)
            ? (int)Math.Max(0, 500 - (Environment.TickCount64 - observed.Observed)) : 500;
        await Task.Delay(wait, ct);
        var temp = Path.Combine(Path.GetTempPath(), "wukong-" + Guid.NewGuid() + ".tmp");
        try
        {
            using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                info.Refresh();
                if (stamp != (source.Length, info.LastWriteTimeUtc)) throw new IOException("File still changing.");
                using var copy = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await source.CopyToAsync(copy, ct);
            }
            using var snapshot = File.OpenRead(temp);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(snapshot, ct));
            if (backupRoot != null)
            {
                var origin = SourceKey(backupRoot);
                if (!store.HasMapBackup(origin, info.Name, hash))
                {
                    snapshot.Position = 0;
                    var result = Parser.Parse(info.Name, snapshot);
                    store.AddMapBackup(origin, info.Name, hash, result);
                    if (JourneyMap.From(result) != null) notify?.Invoke("map-backup", info.Name);
                }
                return stamp;
            }
            var key = SourceKey(path);
            var target = Path.Combine(output, key + "-" + hash + ".json");
            var payload = store.Find(key, hash);
            if (payload == null)
            {
                snapshot.Position = 0;
                var parsed = Parser.Parse(Path.GetFileName(path), snapshot);
                var result = new Snapshot(path, hash, DateTimeOffset.UtcNow, parsed);
                store.Add(key, result);
                payload = store.Find(key, hash) ?? throw new IOException("History entry is missing after insert.");
                notify?.Invoke(parsed.Status, info.Name);
                Log("snapshot", new { file = info.Name, status = parsed.Status, reason = parsed.Reason, level = parsed.Stats?.Level, target });
            }
            // SQLite is authoritative after a crash or a simultaneous scan.
            if (File.Exists(target) && await File.ReadAllTextAsync(target, ct) == payload) return stamp;
            var staging = target + "." + Guid.NewGuid() + ".tmp";
            try
            {
                await File.WriteAllTextAsync(staging, payload, ct);
                File.Move(staging, target, true);
            }
            finally { File.Delete(staging); }
            return stamp;
        }
        finally { File.Delete(temp); }
    }
}




