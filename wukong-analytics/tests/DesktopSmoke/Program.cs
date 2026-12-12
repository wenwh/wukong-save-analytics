using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wukong.Desktop;

internal static class Smoke
{
    // Inputs are a sample and its independently confirmed level. All writes use an isolated fixture.
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (3 or 4 or 7))
            throw new ArgumentException("sample.sav expected-level preview.png [first-journey.sav [earliest-first-journey.sav before-clear.sav after-clear.sav]]");
        // Keep off-screen captures usable when Windows has put the monitor to sleep.
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        var app = new Application();
        app.Resources = new ResourceDictionary { Source = new Uri("/Wukong.Desktop;component/Styles.xaml", UriKind.Relative) };
        var frame = new DispatcherFrame();
        Exception? failure = null;
        Dispatcher.CurrentDispatcher.BeginInvoke(async () =>
        {
            try { await Check(args); }
            catch (Exception ex) { failure = ex; }
            finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        if (failure == null) return 0;
        Console.Error.WriteLine(failure);
        return 1;
    }

    private static void CheckRefights(ItemsControl list, JsonElement bosses)
    {
        if (bosses.ValueKind != JsonValueKind.Array) return;
        string[] levels = ["行者", "入圣", "齐天"];
        var played = bosses.EnumerateArray().Where(b =>
            b.GetProperty("highestPassed").ValueKind == JsonValueKind.Number && b.GetProperty("highestPassed").GetInt64() > 0 ||
            b.GetProperty("best").GetArrayLength() > 0 ||
            b.GetProperty("counts").EnumerateArray().Any(c => c.GetProperty("count").GetInt64() > 0))
            .OrderBy(b => RefightNames.Chapter(b.GetProperty("id").GetInt64())).ThenBy(b => b.GetProperty("id").GetInt64()).ToArray();
        var rows = list.Items.Cast<ChallengeRow>().ToArray();
        if (rows.Length != played.Length || !rows.Select(r => r.Chapter).Distinct()
            .SequenceEqual(list.Items.Groups!.Cast<CollectionViewGroup>().Select(g => g.Name as string)))
            throw new Exception("Refight chapter groups failed.");
        foreach (var pair in rows.Zip(played))
        {
            var (row, boss) = pair;
            var id = boss.GetProperty("id").GetInt64();
            if (row.Title != (RefightNames.Find(id) ?? $"复战对手 {id}") || row.Difficulties?.Length != levels.Length)
                throw new Exception("Refight opponent order or difficulty columns differ from save.");
            var best = boss.GetProperty("best").EnumerateArray().ToArray();
            var counts = boss.GetProperty("counts").EnumerateArray()
                .ToDictionary(c => c.GetProperty("difficulty").GetInt64(), c => c.GetProperty("count").GetInt64());
            for (int i = 0; i < levels.Length; i++)
            {
                long? expectedCount = counts.TryGetValue(i + 1, out var count) ? count : null;
                var fastest = best.Where(b => b.GetProperty("difficulty").ValueKind == JsonValueKind.Number &&
                    b.GetProperty("difficulty").GetInt64() == i + 1 && b.GetProperty("seconds").ValueKind == JsonValueKind.Number)
                    .Select(b => (double?)b.GetProperty("seconds").GetDouble()).Min();
                if (row.Difficulties[i] != new RefightDifficultyRow(levels[i], expectedCount, fastest))
                    throw new Exception("Refight difficulty statistics differ from save.");
            }
            if (row.Battles.Length != best.Length) throw new Exception("Refight battle records are missing.");
            var ordered = best.OrderByDescending(b => b.GetProperty("savedAt").ValueKind == JsonValueKind.Number
                ? b.GetProperty("savedAt").GetInt64() : (long?)null);
            foreach (var (line, battle) in row.Battles.Zip(ordered))
            {
                var field = battle.GetProperty("difficulty");
                long? difficulty = field.ValueKind == JsonValueKind.Number ? field.GetInt64() : null;
                var label = difficulty is >= 1 and <= 3 ? levels[(int)difficulty.Value - 1] :
                    difficulty > 0 ? $"难度 {difficulty}" : "难度未记录";
                if (line.Difficulty != label) throw new Exception("Missing battle difficulty label.");
            }
        }
    }

    private static void CheckBattleDetails(ItemsControl list)
    {
        list.UpdateLayout();
        var rows = list.Items.Cast<ChallengeRow>().Where(row => row.Battles.Length > 0).ToArray();
        var buttons = Descendants<ToggleButton>(list).Where(b => b.Name == "DetailsToggle" && b.IsVisible).ToArray();
        if (!buttons.Select(b => b.DataContext).SequenceEqual(rows))
            throw new Exception("Only challenges with saved battles should offer details.");
        if (rows.Length == 0) return;

        var toggle = buttons[0];
        toggle.IsChecked = true;
        list.UpdateLayout();
        var details = Descendants<ItemsControl>(list).Single(c => c.ItemsSource == rows[0].Battles);
        if (!details.IsVisible || !Descendants<TextBlock>(details).Any(t => t.Text == rows[0].Battles[0].Label))
            throw new Exception("Expanding a challenge did not show the saved battles.");
        toggle.IsChecked = false;
        list.UpdateLayout();
        if (details.IsVisible) throw new Exception("Battle details did not collapse.");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private static async Task Check(string[] args)
    {
        var fixture = Directory.CreateTempSubdirectory("wukong-ui-");
        try
        {
            string saves = fixture.CreateSubdirectory("SaveGames").FullName;
            string nestedSaves = Directory.CreateDirectory(Path.Combine(saves, "另一个账号")).FullName;
            string output = fixture.CreateSubdirectory("results").FullName;
            for (int i = 3; i < args.Length; i++)
            {
                var backup = Directory.CreateDirectory(Path.Combine(fixture.FullName, "SaveGamesBackup", "03DailyBackup", $"fixture-{i}"));
                File.Copy(args[i], Path.Combine(backup.FullName, "ArchiveSaveFile.1.sav"));
            }
            File.WriteAllText(Path.Combine(output, "desktop-directory.txt"), saves);
            var window = new Dashboard(output);
            T Control<T>(string name) where T : FrameworkElement => (T)window.FindName(name);
            var scan = Control<Button>("ScanButton");
            var watch = Control<Button>("WatchButton");
            var export = Control<Button>("ExportOverviewButton");
            var slots = Control<ComboBox>("Slots");
            var saveLocation = Control<Border>("CurrentSaveLocation");
            var saveDirectory = Control<TextBox>("CurrentSaveDirectory");
            var grid = Control<ListBox>("HistoryGrid");
            var report = Control<ArchiveReport>("Report");
            var challengeReport = Control<ChallengeReport>("Challenges");
            T ChallengeControl<T>(string name) where T : FrameworkElement => (T)challengeReport.FindName(name);
            T ReportControl<T>(string name) where T : FrameworkElement => (T)report.FindName(name);
            static async Task Wait(Func<bool> condition)
            {
                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (!condition())
                {
                    if (DateTime.UtcNow >= deadline) throw new TimeoutException("UI condition not met");
                    await Task.Delay(75);
                }
            }
            static void Click(Button btn)
            {
                if (!btn.IsEnabled) throw new InvalidOperationException("Disabled action");
                btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            if (window.WindowState != WindowState.Maximized) throw new Exception("Dashboard does not start maximized.");
            window.WindowState = WindowState.Normal;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = window.Top = -32000;
            window.Show();
            var version = Control<Button>("VersionButton");
            if (version.Content is not string versionLabel || !versionLabel.StartsWith('v') ||
                !Version.TryParse(versionLabel[1..], out _))
                throw new Exception("Version is missing from the dashboard header.");

            var inspectNotes = Dispatcher.CurrentDispatcher.InvokeAsync(() =>
            {
                var notes = window.OwnedWindows.OfType<Window>().Single(entry => entry.Title == "版本变更");
                try
                {
                    var heading = (TextBlock)notes.FindName("CurrentVersion");
                    var entries = (ItemsControl)notes.FindName("Versions");
                    var latest = entries.Items[0];
                    var latestTitle = (string)latest.GetType().GetProperty("Title")!.GetValue(latest)!;
                    var latestChanges = (ICollection<string>)latest.GetType().GetProperty("Changes")!.GetValue(latest)!;
                    if (!heading.Text.EndsWith(versionLabel, StringComparison.Ordinal) ||
                        !latestTitle.StartsWith(versionLabel[1..] + " ·", StringComparison.Ordinal) || latestChanges.Count == 0)
                        throw new Exception("Release notes and the displayed version differ.");
                }
                finally { Click((Button)notes.FindName("CloseButton")); }
            }, DispatcherPriority.ApplicationIdle);
            Click(version);
            await inspectNotes.Task;

            await Wait(() => scan.IsEnabled && Control<TextBlock>("Notice").Text.Contains("未找到"));
            if (slots.Items.Count != 0) throw new Exception("Empty directory showed a slot.");
            if (export.IsEnabled) throw new Exception("Empty directory allowed overview export.");
            if (saveLocation.Visibility != Visibility.Collapsed) throw new Exception("Empty directory showed a save location.");
            if (ReportControl<TextBlock>("Level").Text.Length != 0 || ReportControl<TextBlock>("SpellTotal").Text.Length != 0)
                throw new Exception("Empty save showed player data.");
            File.Copy(args[0], Path.Combine(saves, "ArchiveSaveFile.1.sav"));
            Click(scan);
            await Wait(() => scan.IsEnabled && slots.Items.Count == 1);
            if (saveLocation.Visibility != Visibility.Visible || saveDirectory.Text != saves || !saveDirectory.IsReadOnly)
                throw new Exception("Current save directory is missing or incorrect.");
            if (ReportControl<TextBlock>("Level").Text != args[1] || grid.Items.Count != 1) throw new Exception("Incorrect role data.");
            var avatar = ReportControl<Image>("Avatar").Source as BitmapSource;
            if (avatar is not { PixelWidth: >= 256, PixelHeight: >= 256 })
                throw new Exception($"Expected a high-resolution overview avatar, got {avatar?.PixelWidth}×{avatar?.PixelHeight}.");
            Click(ReportControl<Button>("CollectionLink"));
            if (ReportControl<Border>("CollectionDetail").Visibility != Visibility.Visible ||
                ReportControl<ItemsControl>("NamedItems").Items.Count != 12) throw new Exception("Collection details failed.");
            Click(ReportControl<Button>("CollectionLink"));
            Control<RadioButton>("InventoryTab").IsChecked = true;
            var metric = Control<ComboBox>("Metric");
            metric.SelectedIndex = 1;
            if (!System.Windows.Automation.AutomationProperties.GetName(Control<TrendChart>("Chart")).Contains("灵蕴"))
                throw new Exception("Metric did not change.");
            metric.SelectedIndex = 0;

            var panel = Control<DetailPanel>("ExtraStats");
            var category = (ComboBox)panel.FindName("Category");
            var list = (ListBox)panel.FindName("Rows");
            var snapshot = Directory.GetFiles(output, "*.json").Single();
            using var doc = JsonDocument.Parse(File.ReadAllText(snapshot));
            var parsed = doc.RootElement.GetProperty("parse");
            var created = parsed.GetProperty("header").GetProperty("created");
            var timeLabel = created.ValueKind == JsonValueKind.String && created.GetDateTimeOffset() > DateTimeOffset.UnixEpoch
                ? "开始 " + created.GetDateTimeOffset().ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : "开始时间未知";
            CheckLabel(slots, $"存档 1 · {timeLabel}");
            slots.IsDropDownOpen = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            CheckLabel((ComboBoxItem)slots.ItemContainerGenerator.ContainerFromIndex(0), $"存档 1 · {timeLabel}");
            slots.IsDropDownOpen = false;
            var originalWidth = window.Width;
            window.Width = window.MinWidth;
            window.UpdateLayout();
            var dashboardContent = (FrameworkElement)window.Content;
            var historyTab = Control<RadioButton>("HistoryTab");
            double slotLeft = slots.TranslatePoint(new Point(0, 0), dashboardContent).X;
            double historyRight = historyTab.TranslatePoint(new Point(historyTab.ActualWidth, 0), dashboardContent).X;
            if (slotLeft <= historyRight || slotLeft + slots.ActualWidth > dashboardContent.ActualWidth)
                throw new Exception("The date picker overlaps the navigation or extends beyond the dashboard.");
            window.Width = originalWidth;

            var details = parsed.GetProperty("details");
            var extra = details.GetProperty("extended");
            var checklist = doc.RootElement.GetProperty("parse").GetProperty("checklist");
            static string Counter(JsonElement field) => field.ValueKind == JsonValueKind.Number ? field.GetInt64().ToString("N0") : "";
            static string Fraction(JsonElement field) => field.ValueKind == JsonValueKind.Object ?
                $"{field.GetProperty("found").GetInt32()} / {field.GetProperty("total").GetInt32()}" : "";
            if (ReportControl<TextBlock>("Cycle").Text != Counter(extra.GetProperty("journey")) ||
                ReportControl<TextBlock>("DeathCount").Text != Counter(extra.GetProperty("deaths"))) throw new Exception("Role counters differ from save.");
            string[] categories = ["chapterTimes", "levelTimes", "items", "equipment", "talents", "meditationIds"];
            var raw = (CheckBox)panel.FindName("RawMode");
            if (raw.IsChecked == true || category.SelectedIndex != 2) throw new Exception("Inventory should open with readable names.");
            if (details.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetInt64()==3202 && i.GetProperty("carried").TryGetInt64(out var carried) && carried>0) &&
                !list.Items.Cast<object>().Any(i => i.ToString()!.Contains("老山参"))) throw new Exception("Expected readable item name.");
            raw.IsChecked = true;
            for (int i = 0; i < categories.Length; i++)
            {
                category.SelectedIndex = i;
                var section = details.GetProperty(categories[i]);
                var expected = section.ValueKind == JsonValueKind.Array ? section.GetArrayLength() : 0;
                if (list.Items.Count != expected) throw new Exception($"Incorrect detail list: {categories[i]}");
            }
            raw.IsChecked = false;
            category.SelectedIndex = 2;
            var overview = Control<RadioButton>("OverviewTab");
            Control<RadioButton>("TrendTab").IsChecked = true;
            if (report.IsVisible || export.IsVisible || overview.IsChecked == true) throw new Exception("Trend navigation failed.");
            Control<RadioButton>("HistoryTab").IsChecked = true;
            if (Control<RadioButton>("TrendTab").IsChecked == true) throw new Exception("History navigation failed.");
            overview.IsChecked = true;
            if (!report.IsVisible || !export.IsVisible || !export.IsEnabled) throw new Exception("Overview navigation failed.");
            static string CellProperty(object item, string name) => (string)item.GetType().GetProperty(name)!.GetValue(item)!;
            var collectionRows = ReportControl<ItemsControl>("Collections").Items.Cast<object>().ToDictionary(v => CellProperty(v,"Name"),v => CellProperty(v,"Amount"));
            if (collectionRows.Count != 12 || collectionRows["武器"] != Fraction(checklist.GetProperty("collections").GetProperty("武器")) ||
                ReportControl<TextBlock>("CollectionTotal").Text != Fraction(checklist.GetProperty("collectionTotal")))
                throw new Exception("Incorrect collection layout.");
            var owned = details.GetProperty("equipment").EnumerateArray().Select(i => i.GetProperty("id").GetInt64()).ToHashSet();
            if (collectionRows["法宝"] != $"{new long[]{19001,19002,19004,19005}.Count(owned.Contains)} / 4") throw new Exception("Incorrect vessel count.");
            var chapterRows = ReportControl<ItemsControl>("Chapters");
            if (chapterRows.Items.Count != 6 || !chapterRows.Items.Cast<object>().Select(o => CellProperty(o,"Amount"))
                .SequenceEqual(checklist.GetProperty("shrineChapters").EnumerateArray().Select(c => Fraction(c.GetProperty("progress")))))
                throw new Exception("Shrine chapter data mismatch.");
            ReportControl<RadioButton>("Meditations").IsChecked = true;
            var pointIds = details.GetProperty("meditationIds").EnumerateArray().Select(n => n.GetInt64()).ToHashSet();
            if (CellProperty(chapterRows.Items[0],"Amount") != $"{new long[]{1004,1006,1007}.Count(pointIds.Contains)} / 3" ||
                CellProperty(chapterRows.Items[5],"Amount") != "") throw new Exception("Meditation tab failed.");
            ReportControl<RadioButton>("Shrines").IsChecked = true;
            var challengesTab = Control<RadioButton>("ChallengesTab");
            if (challengeReport.IsVisible || report.FindName("ChallengeList") != null ||
                challengesTab.Parent is not Panel tabs || tabs.Children.IndexOf(challengesTab) != tabs.Children.IndexOf(overview) + 1)
                throw new Exception("Challenge records should have their own tab immediately after the overview.");
            challengesTab.IsChecked = true;
            if (!challengeReport.IsVisible || report.IsVisible || export.IsVisible)
                throw new Exception("Challenge tab did not open independently of the overview.");
            var challengeList = ChallengeControl<ItemsControl>("ChallengeList");
            CheckRefights(challengeList, extra.GetProperty("refights"));
            CheckBattleDetails(challengeList);
            ChallengeControl<RadioButton>("ContinuousTab").IsChecked = true;
            CheckBattleDetails(challengeList);
            if (extra.GetProperty("continuousFights") is { ValueKind: JsonValueKind.Array } gauntlets)
            {
                string[] names = ["三虎", "四僧", "四渎龙神", "六健将", "蛰虫始振", "万样骁凶", "心猿", "梅山故人", "六根一性"];
                var expectedNames = gauntlets.EnumerateArray().Select(g => g.GetProperty("id").GetInt64()).Order()
                    .Select(id => id is >= 1 and <= 9 ? names[(int)id - 1] : $"连战组 {id}");
                var actualNames = challengeList.Items.Cast<ChallengeRow>().Select(row => row.Title);
                if (!actualNames.SequenceEqual(expectedNames)) throw new Exception("Gauntlet titles do not match the game group IDs.");
                foreach (var (row, group) in challengeList.Items.Cast<ChallengeRow>().Zip(gauntlets.EnumerateArray().OrderBy(g => g.GetProperty("id").GetInt64())))
                {
                    var best = group.GetProperty("best");
                    var fastest = best.EnumerateArray().Select(b => b.GetProperty("seconds").Deserialize<double?>()).Min();
                    var attempts = group.GetProperty("count").Deserialize<long?>();
                    if (row.Group != new ContinuousStats(group.GetProperty("passed").GetBoolean(), attempts, fastest) ||
                        row.Battles.Length != best.GetArrayLength() || row.Battles.Any(b => b.Difficulty != null))
                        throw new Exception("Continuous battle statistics differ from the save.");
                }
            }
            ChallengeControl<RadioButton>("RefightTab").IsChecked = true;
            overview.IsChecked = true;
            if (challengeReport.IsVisible || !report.IsVisible || !export.IsVisible)
                throw new Exception("Overview did not restore its independent export.");
            if (args.Length >= 4)
            {
                var journeys = ReportControl<ComboBox>("MapJourney");
                if (journeys.Items.Count != 2 || CellProperty(chapterRows.Items[3],"Amount") != "19 / 20")
                    throw new Exception("Current journey is missing or mixed with another journey.");
                CheckLabel(journeys, "第 2 周目 · 当前");
                ReportControl<RadioButton>("ChapterStatistics").IsChecked = true;
                string[] expectedTimes = ["1 时 59 分","3 时 12 分","4 时 34 分","4 时 25 分","2 时 54 分","4 时 31 分","21 时 37 分 30 秒"];
                string[] expectedDeaths = ["5","7","6","17","8","27","70"];
                if (!chapterRows.Items.Cast<object>().Select(c => CellProperty(c,"Percent")).SequenceEqual(expectedTimes) ||
                    !chapterRows.Items.Cast<object>().Select(c => CellProperty(c,"Amount")).SequenceEqual(expectedDeaths) ||
                    CellProperty(chapterRows.Items[6],"Name") != "六章合计")
                    throw new Exception("Current journey chapter times or death counts differ from verified sample.");
                ReportControl<RadioButton>("Shrines").IsChecked = true;
                var clearTime = ReportControl<TextBlock>("JourneyClearTime");
                if (args.Length == 7 && clearTime.Text != "通关耗时估算　21 小时 20 分 26 秒 – 21 小时 52 分 15 秒")
                    throw new Exception($"Second journey clear window differs from backups: {clearTime.Text}");
                journeys.IsDropDownOpen = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                CheckLabel((ComboBoxItem)journeys.ItemContainerGenerator.ContainerFromIndex(0), "第 2 周目 · 当前");
                CheckLabel((ComboBoxItem)journeys.ItemContainerGenerator.ContainerFromIndex(1), "第 1 周目");
                journeys.SelectedIndex = 1;
                journeys.IsDropDownOpen = false;
                CheckLabel(journeys, "第 1 周目");
                ReportControl<RadioButton>("ChapterStatistics").IsChecked = true;
                if (CellProperty(chapterRows.Items[3],"Percent") != "27 时 09 分" ||
                    CellProperty(chapterRows.Items[3],"Amount") != "297" ||
                    CellProperty(chapterRows.Items[5],"Amount") != "358" ||
                    CellProperty(chapterRows.Items[6],"Percent") != "136 时 20 分 16 秒" ||
                    CellProperty(chapterRows.Items[6],"Amount") != 1528.ToString("N0"))
                    throw new Exception("Historical journey chapter statistics differ from backup.");
                ReportControl<RadioButton>("Shrines").IsChecked = true;
                if (args.Length == 7 && clearTime.Text != "通关耗时上限　143 小时 10 分 25 秒")
                    throw new Exception($"First journey clear upper bound differs from backup: {clearTime.Text}");
                if (CellProperty(chapterRows.Items[3],"Amount") != "20 / 20") throw new Exception("Previous journey shrines failed.");
                ReportControl<RadioButton>("Meditations").IsChecked = true;
                if (CellProperty(chapterRows.Items[3],"Amount") != "6 / 6") throw new Exception("Previous journey meditation failed.");
                journeys.SelectedIndex = 0;
                if (CellProperty(chapterRows.Items[3],"Amount") != "6 / 6") throw new Exception("Current journey meditation failed.");
                ReportControl<RadioButton>("Shrines").IsChecked = true;
                var challenges = ChallengeControl<ItemsControl>("ChallengeList");
                ChallengeControl<RadioButton>("ContinuousTab").IsChecked = true;
                if (challenges.Items.Count != 8 || !ChallengeControl<TextBlock>("ChallengeSummary").Text.Contains("已通关 0"))
                    throw new Exception("Gauntlet groups failed.");
                ChallengeControl<RadioButton>("RefightTab").IsChecked = true;
            }
            var hide = ReportControl<Button>("IdentityToggle");
            var playerName = ReportControl<TextBlock>("PlayerName");
            var platformId = ReportControl<TextBlock>("PlatformId");
            var visibleName = playerName.Text;
            var visibleId = platformId.Text;
            bool canHideIdentity = hide.Visibility == Visibility.Visible;
            if (canHideIdentity)
            {
                Click(hide);
                if (saveLocation.Visibility != Visibility.Collapsed || saveDirectory.Text.Length != 0)
                    throw new Exception("Hidden identity exposed the save directory.");
                var roleName = parsed.GetProperty("header").GetProperty("roleName").GetString();
                if (playerName.Text != (roleName == null ? "存档 1" : "**") ||
                    platformId.Text != (visibleId.Length == 0 ? "" : "**"))
                    throw new Exception("Privacy toggle did not mask the identity.");
            }

            var pageScroll = Control<ScrollViewer>("PageScroll");
            Click(ReportControl<Button>("CollectionLink"));
            ReportControl<RadioButton>("ChapterStatistics").IsChecked = true;
            pageScroll.ScrollToEnd();
            window.UpdateLayout();
            double scrollPosition = pageScroll.VerticalOffset;
            var exported = report.CaptureImage();
            var corner = new byte[4];
            exported.CopyPixels(new Int32Rect(1, 1, 1, 1), corner, 4, 0);
            if (corner[3] == 0) throw new Exception("Overview export rendered a transparent background.");
            if (scrollPosition <= 0 || exported.PixelHeight <= pageScroll.ViewportHeight * exported.DpiY / 96 ||
                pageScroll.VerticalOffset != scrollPosition)
                throw new Exception("Overview export did not capture the full scrollable page.");
            var exportPath = Path.ChangeExtension(args[2], ".overview.png");
            ArchiveReport.SavePng(exported, exportPath);
            using (var stream = File.OpenRead(exportPath))
            {
                var png = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
                if (png.PixelWidth != exported.PixelWidth || png.PixelHeight != exported.PixelHeight)
                    throw new Exception("Saved PNG differs from the captured overview.");
            }
            Click(ReportControl<Button>("CollectionLink"));
            ReportControl<RadioButton>("Shrines").IsChecked = true;
            pageScroll.ScrollToTop();
            var view = (FrameworkElement)window.Content;
            view.Measure(new Size(1060, 860));
            view.Arrange(new Rect(0, 0, 1060, 860));
            view.UpdateLayout();
            var image = new RenderTargetBitmap(1060, 860, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(args[2])) encoder.Save(stream);

            // Capture the full report including chapter exploration, keeping account details hidden.
            ReportControl<RadioButton>("Shrines").IsChecked = true;
            view.Measure(new Size(1060, 1650));
            view.Arrange(new Rect(0, 0, 1060, 1650));
            view.UpdateLayout();
            var full = new RenderTargetBitmap(1060, 1650, 96, 96, PixelFormats.Pbgra32);
            full.Render(view);
            var fullEncoder = new PngBitmapEncoder();
            fullEncoder.Frames.Add(BitmapFrame.Create(full));
            using (var stream = File.Create(Path.ChangeExtension(args[2], ".full.png"))) fullEncoder.Save(stream);

            if (canHideIdentity)
            {
                Click(hide);
                if (playerName.Text != visibleName || platformId.Text != visibleId || saveDirectory.Text != saves)
                    throw new Exception("Privacy toggle did not restore the identity.");
            }
            Click(watch);
            await Wait(() => Control<TextBlock>("Notice").Text.Contains("监听中"));
            File.Copy(args[0], Path.Combine(nestedSaves, "ArchiveSaveFile.2.sav"));
            await Wait(() => slots.Items.Count == 2);
            slots.SelectedIndex = 1;
            if (grid.Items.Count != 1) throw new Exception("Selection mixed slot history.");
            if (saveDirectory.Text != nestedSaves) throw new Exception("Save directory did not follow the selected slot.");
            CheckLabel(slots, $"存档 2 · {timeLabel}");
            Click(watch);
            await Wait(() => scan.IsEnabled);
            window.Close();
            Console.WriteLine("PASS: empty state, scan, stats, switch metric, render, live save, switch slot, stop watcher, close.");
        }
        finally { fixture.Delete(recursive: true); }
    }

    private static void CheckLabel(FrameworkElement control, string expected)
    {
        control.UpdateLayout();
        var labels = Descendants<TextBlock>(control).Select(t => t.Text).ToArray();
        if (!labels.SequenceEqual(new[] { expected }))
            throw new Exception($"Expected rendered label [{expected}], found [{string.Join(" | ", labels)}].");
    }
}





