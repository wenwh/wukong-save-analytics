using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Wukong.Desktop;

internal record Slot(string Key, string Name, string Detail, HistoryEntry[] Entries, SaveDetails? Expanded, ArchiveHeader? Header,
    JourneyMap[] Journeys, Dictionary<long, JourneyCompletion> Completions)
{
    public string SelectionLabel => Header?.Created is DateTimeOffset created && created > DateTimeOffset.UnixEpoch
        ? $"{Name} · 开始 {created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}"
        : $"{Name} · 开始时间未知";
}
internal record SaveRow(string Time, string Level, string Will, string Experience, string Duration);

public partial class Dashboard : Window
{
    private readonly string output;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private string? root;
    private CancellationTokenSource? cancel;
    private Task operation = Task.CompletedTask;
    private bool watching, dirty, closing;
    private int refreshId;
    private string? lastReadError;

    public Dashboard(string outputDirectory)
    {
        output = Path.GetFullPath(outputDirectory);
        InitializeComponent();
        VersionButton.Content = $"v{AppVersion.Current}";
        Report.IdentityDisplayChanged += RenderSaveLocation;
        // Keep the title and actions reachable on smaller displays and high DPI desktops.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        timer.Tick += async (_, _) =>
        {
            if (!dirty || closing) return;
            dirty = false;
            await RefreshHistory();
        };
        Loaded += async (_, _) => await Initialize();
        Closing += CloseDashboard;
    }

    private void ShowReleaseNotes(object sender, RoutedEventArgs e) =>
        new ReleaseNotesWindow { Owner = this }.ShowDialog();

    private void ExportOverview(object sender, RoutedEventArgs e)
    {
        if (OverviewTab.IsChecked != true || Slots.SelectedItem is not Slot slot) return;
        try
        {
            var image = Report.CaptureImage();
            var dialog = new SaveFileDialog
            {
                Title = "保存存档总览图片",
                Filter = "PNG 图片 (*.png)|*.png",
                DefaultExt = ".png",
                FileName = $"{slot.Name}-存档总览-{DateTime.Now:yyyyMMdd-HHmmss}"
            };
            if (dialog.ShowDialog(this) != true) return;
            ArchiveReport.SavePng(image, dialog.FileName);
            Notice.Text = $"图片已保存 · {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Notice.Text = $"导出图片失败 · {error.Message}";
        }
    }

    private async Task Initialize()
    {
        try
        {
            var pref = Path.Combine(output, "desktop-directory.txt");
            var configured = File.Exists(pref) ? File.ReadAllText(pref).Trim() : null;
            SetDirectory(Directory.Exists(configured) ? configured! : App.ConfiguredRoot());
            if (root == null)
            {
                await RefreshHistory();
                Notice.Text = "请选择游戏的 SaveGames 目录以开始扫描。";
            }
            else await Start(false);
        }
        catch (Exception)
        {
            SetDirectory(null);
            await RefreshHistory();
            Notice.Text = "请选择游戏的 SaveGames 目录以开始扫描。";
        }
    }

    private void SetDirectory(string? directory)
    {
        root = directory == null ? null : Path.GetFullPath(directory);
        DirectoryLabel.Text = root == null ? "尚未选择" : Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        DirectoryLabel.ToolTip = root;
        UpdateActions();
    }

    private async void ChooseDirectory(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择黑神话：悟空的 SaveGames 目录", Multiselect = false };
        if (Directory.Exists(root)) dialog.InitialDirectory = root;
        if (dialog.ShowDialog(this) != true) return;
        SetDirectory(dialog.FolderName);
        Slots.ItemsSource = null;
        await Start(false);
    }

    private async void ScanNow(object sender, RoutedEventArgs e) => await Start(false);
    private async void ToggleWatch(object sender, RoutedEventArgs e)
    {
        if (watching) { cancel?.Cancel(); UpdateActions(); }
        else await Start(true);
    }

    private Task Start(bool live)
    {
        if (!operation.IsCompleted || root == null || closing) return operation;
        operation = RunCapture(root, live);
        return operation;
    }

    private async Task RunCapture(string path, bool live)
    {
        using var lifetime = new CancellationTokenSource();
        cancel = lifetime;
        watching = live;
        UpdateActions();
        timer.Start();
        lastReadError = null;
        int unsupported = 0, invalid = 0;
        Notice.Text = live ? "正在启动监听并检查已有存档…" : "正在检查存档…";
        try
        {
            void Report(string type, string detail) => Dispatcher.BeginInvoke(() =>
            {
                if (closing || cancel != lifetime) return;
                switch (type)
                {
                    case "ready":
                        try { File.WriteAllText(Path.Combine(output, "desktop-directory.txt"), path); }
                        catch (IOException) { /* The current selection still works for this session. */ }
                        catch (UnauthorizedAccessException) { }
                        dirty = true;
                        if (live) Notice.Text = "监听中，保存游戏后会自动更新。";
                        break;
                    case "decoded": dirty = true; Notice.Text = $"已读取 {detail}"; break;
                    case "map-backup": dirty = true; break;
                    case "invalid": invalid++; Notice.Text = $"校验或结构异常：{detail}"; break;
                    case "unsupported": unsupported++; if (!live) Notice.Text = $"已跳过未支持的存档：{detail}"; break;
                    case "error": lastReadError = detail; Notice.Text = $"读取或输出失败：{detail}"; break;
                }
            }, DispatcherPriority.Normal);
            var rc = await Task.Run(() => App.Capture(path, null, output, !live, lifetime.Token, Report));
            if (!closing)
            {
                await RefreshHistory();
                if (rc != 0) Notice.Text = $"部分文件未能读取。{lastReadError}";
                else if (live) Notice.Text = "监听已停止。";
                else if (Slots.Items.Count == 0) Notice.Text = "未找到可解析的编号角色存档。请确认目录与存档版本。";
                else Notice.Text = $"扫描完成 · {Slots.Items.Count} 组角色记录";
                if (unsupported + invalid > 0) Notice.Text += $"　未支持 {unsupported} 份，异常 {invalid} 份（本次新增）。";
            }
        }
        catch (OperationCanceledException)
        {
            if (!closing) { await RefreshHistory(); Notice.Text = "监听已停止。"; }
        }
        catch (Exception e)
        {
            if (!closing) Notice.Text = $"操作未完成：{e.Message}";
        }
        finally
        {
            timer.Stop();
            cancel = null;
            watching = false;
            UpdateActions();
        }
    }

    private async Task RefreshHistory()
    {
        int request = ++refreshId;
        var directory = root;
        try
        {
            var groups = await Task.Run(() =>
            {
                if (!File.Exists(Path.Combine(output, HistoryStore.FileName))) return Array.Empty<Slot>();
                using var store = new HistoryStore(output, readOnly: true);
                var origin = App.BackupRoot(directory) is { } backup ? App.SourceKey(backup) : null;
                return store.History(directory).GroupBy(r => (r.SlotKey, r.ArchiveKey)).Select(g =>
                {
                    var rows = g.ToArray();
                    var entry = rows[^1];
                    var number = entry.File.Split('.').ElementAtOrDefault(1);
                    var parsed = store.ReadDetails(entry.SlotKey, entry.Sha256);
                    var progress = parsed?.Details?.Extended;
                    var snapshots = store.BackupMaps(origin, entry.File, entry.ArchiveKey)
                        .Concat(rows.SkipLast(1).Where(e => e.ArchiveKey != null)
                            .Select(e => JourneyMap.From(store.ReadDetails(e.SlotKey, e.Sha256))).OfType<JourneyMap>())
                        .Where(m => (entry.Saved == null || m.Saved == null || m.Saved <= entry.Saved) &&
                            (progress?.Journey == null || m.Number <= progress.Journey))
                        .ToLookup(m => m.Number);
                    var maps = snapshots.ToDictionary(g => g.Key, g => g.MaxBy(m => m.Saved)!);
                    if (JourneyMap.From(parsed) is { } current) maps[current.Number] = current;
                    var completions = maps.ToDictionary(pair => pair.Key, pair => JourneyCompletion.From(pair.Value, snapshots[pair.Key]));
                    foreach (var time in progress?.JourneyPlayTimes ?? [])
                    {
                        if (progress?.Journey is long activeJourney && time.Number > activeJourney) continue;
                        if (maps.TryGetValue(time.Number, out var map)) maps[time.Number] = map with { PlayedSeconds = time.Seconds };
                        else maps[time.Number] = new(time.Number, null, null, null, PlayedSeconds: time.Seconds);
                    }
                    return new Slot($"{g.Key.SlotKey}/{g.Key.ArchiveKey}", $"存档 {number}",
                        $"等级 {entry.Stats.Level}  ·  {rows.Length} 次记录", rows, parsed?.Details, parsed?.Header,
                        maps.Values.OrderByDescending(m => m.Number).ToArray(), completions);
                }).OrderByDescending(s => s.Entries[^1].Saved).ToArray();
            });
            if (closing || request != refreshId) return;
            var priorKey = (Slots.SelectedItem as Slot)?.Key;
            Slots.ItemsSource = groups;
            Slots.SelectedItem = groups.FirstOrDefault(g => g.Key == priorKey) ?? groups.FirstOrDefault();
            RenderSlot();
        }
        catch (Exception e) { if (!closing) Notice.Text = $"历史记录读取失败：{e.Message}"; }
    }

    private void SelectSlot(object sender, SelectionChangedEventArgs e) => RenderSlot();
    private void SelectMetric(object sender, SelectionChangedEventArgs e) => RenderSlot();
    private void SwitchPage(object sender, RoutedEventArgs e) => PageScroll?.ScrollToTop();

    private void RenderSaveLocation()
    {
        var latest = (Slots.SelectedItem as Slot)?.Entries.LastOrDefault();
        var directory = Report.IsIdentityHidden ? null : Path.GetDirectoryName(latest?.SourcePath);
        CurrentSaveDirectory.Text = directory ?? "";
        CurrentSaveLocation.Visibility = string.IsNullOrEmpty(directory) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RenderSlot()
    {
        if (Chart == null || HistoryGrid == null) return;
        var slot = Slots.SelectedItem as Slot;
        var rows = slot?.Entries ?? [];
        var latest = rows.LastOrDefault();
        var stats = latest?.Stats;
        ExportOverviewButton.IsEnabled = slot != null;
        Report.Show(slot);
        Challenges.Show(slot?.Expanded?.Extended);
        RenderSaveLocation();
        Xp.Text = Number(stats?.Experience);
        TotalXp.Text = Number(stats?.TotalExperience);
        Sparks.Text = Number(stats?.UnspentSparks);
        ExtraStats.ShowDetails(slot?.Expanded);
        Chart.SetSeries(rows, Metric.SelectedIndex);
        ChartNote.Text = rows.Length switch
        {
            0 => "扫描后显示趋势。", 1 => "已记录首个数据点，下次保存后可查看变化。",
            _ => $"按保存时间排列 · 显示最近 {Math.Min(rows.Length, 120)} 份快照"
        };
        Count.Text = rows.Length > 50 ? $"最近 50 / 共 {rows.Length} 份" : $"共 {rows.Length} 份";
        HistoryGrid.ItemsSource = rows.Reverse().Take(50).Select(r => new SaveRow(LocalTime(r.Saved), Number(r.Stats.Level),
            Number(r.Stats.Will), Number(r.Stats.TotalExperience), CompactTime(r.Stats.PlayTimeSeconds))).ToArray();
    }

    private static string Number(long? n) => n?.ToString("N0") ?? "";
    private static string LocalTime(DateTimeOffset? t) => t?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "";
    private static string CompactTime(double? seconds) => seconds is double s ? $"{Math.Floor(s / 3600):0}时{Math.Floor(s / 60) % 60:00}分" : "";

    private void UpdateActions()
    {
        ChooseButton.IsEnabled = cancel == null;
        ScanButton.IsEnabled = root != null && cancel == null;
        WatchButton.IsEnabled = root != null && (cancel == null || watching && !cancel.IsCancellationRequested);
        WatchButton.Content = watching ? "停止监听" : "开启监听";
        WatchStatus.Text = watching ? "正在监听" : cancel == null ? "监听已关闭" : "正在扫描";
        StatusLight.Fill = new SolidColorBrush(watching ? Color.FromRgb(166, 201, 139) : Color.FromRgb(171, 173, 155));
    }

    private async void CloseDashboard(object? sender, CancelEventArgs e)
    {
        if (operation.IsCompleted) { closing = true; timer.Stop(); return; }
        e.Cancel = true;
        if (closing) return;
        closing = true;
        timer.Stop();
        cancel?.Cancel();
        await operation;
        Close();
    }
}



