using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace Wukong.Desktop;

internal record CollectionCell(string Name, Geometry Icon, string Amount, string Note, Visibility BarVisibility, GridLength Reached, GridLength Remainder);
internal record IconCell(string Name, string Amount, string Detail, Geometry Icon);
internal record NamedGroup(string Name, string Detail);
internal record JourneyChoice(long Number, string Label, JourneyMap? Map, JourneyCompletion? Completion = null);
internal record ChapterCell(string Name, string Percent, string Amount, string Detail, Completion? Progress, bool IsTotal = false)
{
    public Visibility BarVisibility => Progress == null ? Visibility.Collapsed : Visibility.Visible;
    public GridLength Reached => new(Progress?.Found ?? 0, GridUnitType.Star);
    public GridLength Remainder => new(Progress == null ? 1 : Progress.Total - Progress.Found, GridUnitType.Star);
}

public partial class ArchiveReport : UserControl
{
    // Small inline category marks are navigation aids. None is a player-owned item image.
    private static readonly Dictionary<string, Geometry> SectionIcons = new()
    {
        ["小妖"] = Geometry.Parse("M5,11 L2,4 L8,8 Q12,5 16,8 L22,4 L19,11 Q20,17 12,22 Q4,17 5,11 M8,13 L10,14 M14,14 L16,13"),
        ["头目"] = Geometry.Parse("M3,10 Q12,0 21,10 L19,15 L17,15 L17,19 L12,22 L7,19 L7,15 L5,15 Z M12,5 L12,12 M7,11 L10,13 M14,13 L17,11"),
        ["妖王"] = Geometry.Parse("M4,16 L2,6 L8,11 L12,3 L16,11 L22,6 L20,16 Z M5,20 L19,20 M12,13 L12,14"),
        ["人物"] = Geometry.Parse("M4,3 L20,3 L20,21 L4,21 Z M10,6 Q16,6 15,11 Q14,15 11,13 Q8,12 9,8 Z M7,18 Q12,13 17,18"),
        ["奇术"] = Geometry.Parse("M5,3 L19,3 L19,21 L5,21 Z M8,8 L16,8 M12,6 L12,18 M8,14 L12,10 L16,14"),
        ["身法"] = Geometry.Parse("M3,10 Q7,5 13,7 Q18,9 21,5 M3,14 Q8,9 14,11 Q17,12 21,10 M6,19 Q10,15 17,16"),
        ["毫毛"] = Geometry.Parse("M3,21 Q8,15 19,5 M7,17 Q6,8 21,3 Q21,12 12,16 M12,13 L12,9 M15,10 L19,9"),
        ["变化"] = Geometry.Parse("M3,9 A9,9 0 0 1 19,6 L21,9 M21,4 L21,9 L16,9 M21,15 A9,9 0 0 1 5,18 L3,15 M3,20 L3,15 L8,15 M12,9 L15,12 L12,15 L9,12 Z")
    };
    private static readonly (string Name, string Icon)[] Categories =
    [
        ("武器", "M4,21 L18,4 M3,19 L6,22 M16,3 L19,6 M6,16 L8,18 M14,7 L16,9"),
        ("法宝", "M12,2 L15,8 L21,10 L16,15 L17,21 L12,18 L7,21 L8,15 L3,10 L9,8 Z M9,12 L12,9 L15,12 L12,15 Z"),
        ("精魄", "M12,2 C14,9 20,8 19,15 C19,21 12,23 8,20 C4,18 4,13 7,9 C7,13 10,12 10,10 Q10,5 12,2 Z"),
        ("头冠", "M2,8 L6,13 L11,5 L15,13 L21,8 L18,18 L5,18 Z M5,20 L18,20"),
        ("衣甲", "M7,3 L3,7 L1,12 L6,14 L7,11 L7,20 L17,20 L17,11 L18,14 L23,12 L21,7 L17,3 L12,7 Z M9,9 L15,15"),
        ("臂甲", "M6,17 L14,4 L20,7 L13,21 Z M9,14 L15,17 M12,10 L17,13 M5,18 L10,22"),
        ("腿甲", "M6,2 L13,3 L11,13 L14,18 L8,21 L3,20 L6,13 Z M15,4 L20,5 L18,14 L20,18 L15,20"),
        ("珍玩", "M4,6 C10,-1 19,4 20,11 C21,17 15,21 10,19 C3,17 1,10 4,6 Z M7,8 C12,4 17,9 16,13 C15,17 9,15 7,12 Q6,10 7,8 Z"),
        ("葫芦", "M12,2 Q16,1 16,4 Q19,7 15,10 C21,12 21,19 15,21 C9,23 4,19 5,15 Q5,12 10,9 Q6,5 10,3 Z"),
        ("酒", "M8,3 L16,3 L15,6 L15,9 Q22,14 18,19 Q16,22 9,21 Q2,19 5,13 L9,8 Z M8,6 L16,6"),
        ("泡酒物", "M5,6 L9,4 L10,8 C15,11 15,17 10,19 C5,22 1,17 3,13 L6,9 Z M16,6 Q22,1 21,9 Q19,14 14,13 Z"),
        ("种子", "M3,16 Q3,5 19,4 Q21,15 9,18 Q5,19 3,16 Z M4,16 Q10,11 17,7")
    ];
    internal static IReadOnlyList<string> ChapterNames { get; } = ["第一回　火照黑云","第二回　风起黄昏","第三回　夜生白露","第四回　曲度紫鸳","第五回　日落红尘","第六回　未竟"];
    private static readonly Dictionary<string,string> Notes = new()
    {
        ["法宝"]="按存档里的法宝编号去重。", ["珍玩"]="按常规收集的 36 种珍玩核对。风铎属于额外奖励。",
        ["泡酒物"]="按随身或仓库里实际持有的种类核对。", ["种子"]="按获得记录核对，交付后仍计入。",
        ["武器"]="按已激活武器列表核对常规清单，含已换铸的武器。", ["精魄"]="按精魄收集成就中已完成的不同条目计数。",
        ["葫芦"]="常规九种，升级款合并，额外的争先红葫芦单列。", ["酒"]="按常规九种酒核对，合并已核实的升级款。"
    };
    private static readonly (string Category, (long Id, string Name)[] Items)[] Catalog =
    [
        ("法宝", [(19001,"辟火罩"), (19002,"定风珠"), (19004,"绣花针"), (19005,"芭蕉扇")]),
        ("珍玩", [(16002,"猫睛宝串"), (16003,"玛瑙罐"), (16004,"虎头牌"), (16013,"金色鲤"), (16014,"玉兔"), (16017,"日金乌")]),
        ("泡酒物", [(2301,"净瓶柳叶"), (2302,"百花蕤"), (2303,"龟泪"), (2304,"困龙须"), (2305,"灵台药苗"), (2307,"瑶池莲子"),
            (2310,"梭罗琼芽"), (2312,"霹雳角"), (2313,"倒马毒钩"), (2314,"紫纹缃核"), (2316,"铁弹"), (2319,"血杞子"),
            (2321,"火焰丹头"), (2323,"胆中珠"), (2325,"嫩玉藕"), (2327,"青山骨")]),
        ("种子", [(6001,"碧藕种子"), (6002,"九叶灵芝草种子"), (6003,"猴头菌种子"), (6004,"漱玉花种子"),
            (6005,"火铃草种子"), (6006,"珠树种子"), (6007,"交梨种子"), (6012,"甘草种子"),
            (6015,"火枣种子"), (6016,"千年人参种子"), (6017,"龙胆种子"), (6018,"地莲种子")])
    ];
    private SaveDetails? details;
    private ChecklistReport? checklist;
    private string? player, platform, slotName;
    private bool hideIdentity;
    internal bool IsIdentityHidden => hideIdentity;
    internal event Action? IdentityDisplayChanged;
    private string? mapSlotKey;
    private long? selectedJourney;
    private bool changingJourneys;

    public ArchiveReport()
    {
        InitializeComponent();
        // WPF defaults to the first ICO frame (16×16). Use the largest for both display and export.
        if (Avatar.Source is BitmapFrame { Decoder: IconBitmapDecoder icon })
            Avatar.Source = icon.Frames.MaxBy(frame => frame.PixelWidth);
        Show(null);
    }

    internal BitmapSource CaptureImage()
    {
        UpdateLayout();
        if (ActualWidth <= 0 || ActualHeight <= 0)
            throw new InvalidOperationException("存档总览尚未显示。");

        const double margin = 20;
        var area = new Rect(margin, margin, ActualWidth, ActualHeight);
        var canvas = new Rect(0, 0, area.Right + margin, area.Bottom + margin);
        var offset = VisualTreeHelper.GetOffset(this);
        const double maxPixelsPerSide = 16384;
        double scale = Math.Min(1.5, maxPixelsPerSide / Math.Max(canvas.Width, canvas.Height));
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle((Brush)FindResource("Paper"), null, canvas);
            // Map the report's own layout rectangle instead of the scroll viewport.
            drawing.DrawRectangle(new VisualBrush(this)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(offset.X, offset.Y, area.Width, area.Height),
                Stretch = Stretch.Fill
            }, null, area);
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(canvas.Width * scale),
            (int)Math.Ceiling(canvas.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    internal static void SavePng(BitmapSource bitmap, string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择 .png 图片文件。");

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string staging = Path.Combine(Path.GetDirectoryName(path)!, $".wukong-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write))
                encoder.Save(stream);
            File.Move(staging, path, overwrite: true);
        }
        finally { File.Delete(staging); }
    }

    internal void Show(Slot? slot)
    {
        var latest = slot?.Entries.LastOrDefault();
        var stats = latest?.Stats;
        details = slot?.Expanded;
        checklist = details == null ? null : ArchiveChecklist.Build(details);
        player = slot?.Header?.RoleName;
        platform = slot?.Header?.PlatformId;
        slotName = slot?.Name;
        UpdateIdentity();
        Level.Text = stats?.Level.ToString("N0") ?? "";
        Will.Text = stats?.Will?.ToString("N0") ?? "";
        Cycle.Text = details?.Extended?.Journey?.ToString("N0") ?? "";
        DeathCount.Text = details?.Extended?.Deaths?.ToString("N0") ?? "";
        Duration.Text = stats?.PlayTimeSeconds is double seconds ? $"{seconds / 3600:N1} 小时" : "";
        SaveTime.Text = latest?.Saved is DateTimeOffset saved ? $"最近保存　{saved.ToLocalTime():yyyy-MM-dd HH:mm}" : "";
        Collections.ItemsSource = Categories.Select(c =>
        {
            var result = checklist?.Collections.GetValueOrDefault(c.Name);
            var records = checklist?.RecordedCounts.GetValueOrDefault(c.Name);
            var note = Notes.GetValueOrDefault(c.Name) ?? "常规防具清单含起始三件防具，同款强化等级合并。";
            if (records.HasValue) note += $" 背包现有 {records:N0} 个不同编号。";
            return new CollectionCell(c.Name, Geometry.Parse(c.Icon), result?.Fraction ?? (records.HasValue ? $"持有 {records:N0}" : ""), note,
                result == null ? Visibility.Collapsed : Visibility.Visible,
                new GridLength(result?.Found ?? 0, GridUnitType.Star),
                new GridLength(result == null ? 1 : result.Total - result.Found, GridUnitType.Star));
        }).ToArray();
        CollectionTotal.Text = checklist?.CollectionTotal?.Fraction ?? "";
        var loadout = details?.Extended?.Loadout ?? [];
        string[] positions = ["武器","法宝","精魄","葫芦","酒","头冠","衣甲","臂甲","腿甲","珍玩"];
        GearSlots.ItemsSource = positions.Select(position =>
        {
            var worn = loadout.Where(x => x.Slot == position).OrderBy(x => x.Position).ToArray();
            var labels = worn.Select(x => EquipmentCatalog.Name(x.Id))
                .OfType<string>().GroupBy(s => s).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key);
            return new IconCell(position, string.Join("、", labels), string.Join("、", worn.Select(x => x.Id)),
                Geometry.Parse(Categories.First(c => c.Name == position).Icon));
        }).ToArray();
        var journal = checklist?.Journal;
        var journalTotal = journal?.Groups.Count == 4 && journal.Groups.Values.All(g => g != null)
            ? journal.Groups.Values.Sum(g => g!.Total) : (int?)null;
        JournalCount.Text = journal?.CompletedPortraits is int portraits
            ? (journalTotal.HasValue ? $"{portraits} / {journalTotal}" : $"已完成 {portraits} 幅画像") : "";
        PortraitGroups.ItemsSource = new[] {"小妖","头目","妖王","人物"}.Select(name =>
            new IconCell(name, journal?.Groups.GetValueOrDefault(name)?.Fraction ?? "", "", SectionIcons[name])).ToArray();
        var gearIds = details?.Equipment?.Select(e => e.Id).ToHashSet();
        var itemIds = details?.Items?.Select(i => i.Id).ToHashSet();
        var heldIds = details?.Items?.Where(i => i.Carried > 0 || i.Stored > 0).Select(i => i.Id).ToHashSet();
        var named = Catalog.Select(group =>
        {
            var owned = group.Category switch { "种子" => itemIds, "泡酒物" => heldIds, _ => gearIds };
            return new NamedGroup(group.Category, string.Join(" · ", group.Items.Where(i => owned?.Contains(i.Id) == true).Select(i => i.Name)));
        }).ToDictionary(g => g.Name);
        var knownArmor = (gearIds ?? []).Concat(details?.Extended?.Requirements?.FirstOrDefault(r => r.Id == 81079)?.Matched ?? []).ToHashSet();
        foreach (var (category, families) in EquipmentCatalog.Armor)
            named[category] = new(category, string.Join(" · ", families.Where(f => f.Any(knownArmor.Contains))
                .Select(f => f.Select(EquipmentCatalog.Name).FirstOrDefault(n => n != null)).OfType<string>()));
        var extra = details?.Extended;
        named["武器"] = Named("武器", extra?.ActivatedWeapons?.Where(EquipmentCatalog.Weapons.Contains));
        named["葫芦"] = Named("葫芦", gearIds?.Where(EquipmentCatalog.Gourds.Contains));
        named["酒"] = Named("酒", extra?.Wines);
        named["精魄"] = Named("精魄", extra?.Spirits);
        NamedItems.ItemsSource = Categories.Select(c => named[c.Name]).ToArray();
        var ids = details?.SpellIds?.ToHashSet();
        SpellTotal.Text = checklist?.ArtsTotal?.Fraction ?? "";
        Spells.ItemsSource = ArchiveChecklist.Arts.Select(g => new IconCell(g.Group,
            checklist?.Arts[g.Group]?.Fraction ?? "", ids == null ? "" :
            string.Join(" · ", g.Names.Where((name, i) => ids.Contains(g.Ids[i]))), SectionIcons[g.Group])).ToArray();
        SetJourneys(slot);
    }

    private static NamedGroup Named(string category, IEnumerable<long>? ids) => new(category,
        string.Join(" · ", ids?.Select(EquipmentCatalog.Name).OfType<string>().Distinct() ?? []));

    private void ToggleIdentity(object sender, RoutedEventArgs e)
    {
        hideIdentity = !hideIdentity;
        UpdateIdentity();
        IdentityDisplayChanged?.Invoke();
    }
    private void UpdateIdentity()
    {
        const string mask = "**";
        PlayerName.Text = hideIdentity && player != null ? mask : player ?? slotName ?? "";
        PlatformId.Text = hideIdentity && platform != null ? mask : platform ?? "";
        IdentityToggle.Content = hideIdentity ? "显示身份" : "隐藏身份";
        IdentityToggle.Visibility = player == null && platform == null ? Visibility.Collapsed : Visibility.Visible;
    }
    private void SelectMap(object sender, RoutedEventArgs e) => RenderMap();
    private void SetJourneys(Slot? slot)
    {
        if (slot != null && mapSlotKey != slot.Key) { mapSlotKey = slot.Key; selectedJourney = null; }
        var current = slot?.Expanded?.Extended?.Journey;
        List<JourneyChoice> choices = [];
        long? previous = null;
        foreach (var map in slot?.Journeys ?? [])
        {
            if (previous is long last && last - map.Number > 1) AddMissing(map.Number + 1, last - 1);
            choices.Add(new(map.Number, $"第 {map.Number} 周目" + (map.Number == current ? " · 当前" : ""), map,
                slot?.Completions.GetValueOrDefault(map.Number)));
            previous = map.Number;
        }
        if (previous > 1) AddMissing(1, previous.Value - 1);
        if (slot != null && current == null)
            choices.Insert(0, new(0, "当前存档 · 周目未知", new(0,slot.Header?.Saved, details?.Extended?.RebirthPoints,details?.MeditationIds)));
        changingJourneys = true;
        MapJourney.ItemsSource = choices;
        MapJourney.SelectedItem = choices.Find(c => c.Number == selectedJourney) ??
            choices.Find(c => c.Number == (current ?? 0)) ?? choices.FirstOrDefault();
        changingJourneys = false;
        RenderMap();

        void AddMissing(long from, long to) => choices.Add(new(from,
            from == to ? $"第 {from} 周目 · 无存档记录" : $"第 {from}–{to} 周目 · 无存档记录", null));
    }
    private void ChangeJourney(object sender, SelectionChangedEventArgs e)
    {
        if (changingJourneys) return;
        selectedJourney = (MapJourney.SelectedItem as JourneyChoice)?.Number;
        RenderMap();
    }
    private void RenderMap()
    {
        if (Chapters == null) return;
        bool meditation = Meditations?.IsChecked == true;
        bool statistics = ChapterStatistics?.IsChecked == true;
        var choice = MapJourney?.SelectedItem as JourneyChoice;
        var map = choice?.Map;
        var ids = map?.Meditations;
        var shrineRows = ShrineCatalog.Match(map?.Shrines);
        var count = statistics ? "" : meditation ? (ids == null ? "" : $"已记录 {ids.Length} 个打坐点") :
            map?.Shrines != null ? $"庙名核对 {shrineRows.Sum(s => s.Progress!.Found)} / {shrineRows.Sum(s => s.Progress!.Total)}" : "";
        var saved = map?.Saved?.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        MapCount.Text = choice != null && saved == null && count.Length == 0 ? "无章回快照" :
            string.Join("　·　", new[] { saved == null ? "" : $"存档时间 {saved}", count }.Where(t => t.Length > 0));
        RenderJourneyTime(choice);
        MeditationNote.Visibility = meditation && map != null ? Visibility.Visible : Visibility.Collapsed;
        ChapterStatisticsNote.Visibility = statistics ? Visibility.Visible : Visibility.Collapsed;
        ChapterValueHeader.Text = statistics ? "累计用时" : "清单完成度";
        ChapterCountHeader.Text = statistics ? "死亡次数" : "解锁数";
        Chapters.ItemsSource = statistics ? ChapterStatisticsRows(map) : ChapterNames.Select((name, index) =>
        {
            var temples = shrineRows[index];
            var match = meditation ? ArchiveChecklist.Match(ids, ArchiveChecklist.MeditationPoints[index]) : temples.Progress;
            string note = meditation || temples?.Active == null ? "" : string.Join(" · ", temples.Active);
            if (!meditation && temples?.Unmatched is { Length: > 0 } missing)
                note = string.Join("\n", new[] { note, "清单中未匹配　" + string.Join(" · ", missing) }.Where(s => s.Length > 0));
            return new ChapterCell(name, match?.Percent ?? "", match?.Fraction ?? "", note, match);
        }).ToArray();
    }
    private static IEnumerable<ChapterCell> ChapterStatisticsRows(JourneyMap? map)
    {
        var times = (map?.ChapterTimes ?? []).Where(t => t.GroupId == map?.Number).ToLookup(t => t.Id);
        var rows = ChapterNames.Select((name, index) =>
        {
            long chapterId = (index + 1) * 10;
            var matches = times[chapterId].Take(2).ToArray();
            double? seconds = matches.Length == 1 ? matches[0].Seconds : null;
            var deaths = map?.ChapterDeaths?.FirstOrDefault(d => d.ChapterId == chapterId)?.Count;
            return (Name: name, Seconds: seconds, Deaths: deaths);
        }).ToArray();

        foreach (var row in rows)
            yield return new(row.Name, row.Seconds is double seconds ? ChapterDuration(seconds) : "",
                row.Deaths?.ToString("N0") ?? "", "", null);

        var timed = rows.Where(row => row.Seconds.HasValue).ToArray();
        var counted = rows.Where(row => row.Deaths.HasValue).ToArray();
        if (timed.Length == 0 && counted.Length == 0) yield break;
        string label = timed.Length == rows.Length && counted.Length == rows.Length ? "六章合计" : "已记录合计";
        yield return new(label,
            timed.Length == 0 ? "" : ChapterDuration(timed.Sum(row => row.Seconds!.Value), includeSeconds: true),
            counted.Length == 0 ? "" : counted.Sum(row => (decimal)row.Deaths!.Value).ToString("N0"), "", null, true);
    }
    private static string ChapterDuration(double seconds, bool includeSeconds = false)
    {
        var minutes = $"{Math.Floor(seconds / 3600):0} 时 {Math.Floor(seconds / 60) % 60:00} 分";
        return includeSeconds ? $"{minutes} {Math.Floor(seconds) % 60:00} 秒" : minutes;
    }
    private void RenderJourneyTime(JourneyChoice? choice)
    {
        var completion = choice?.Completion;
        var played = choice?.Map?.PlayedSeconds;
        JourneyTimeCard.Visibility = completion?.Cleared == null && played == null ? Visibility.Collapsed : Visibility.Visible;
        JourneyClearTime.Text = completion switch
        {
            { UpperSeconds: double upper, LowerSeconds: double lower } =>
                $"通关耗时估算　{PlayDuration(Math.Floor(lower))} – {PlayDuration(Math.Ceiling(upper))}",
            { UpperSeconds: double upper } => $"通关耗时上限　{PlayDuration(Math.Ceiling(upper))}",
            { Cleared: true } => "主线已通关 · 耗时缺记录",
            { Cleared: false } => "该周目存档尚未通关",
            _ => "通关耗时缺记录"
        };
        var evidence = completion?.FirstClearedSave is DateTimeOffset clear
            ? completion.BeforeClear is DateTimeOffset before
                ? $"通关时间窗 {before.ToLocalTime():MM-dd HH:mm:ss} – {clear.ToLocalTime():MM-dd HH:mm:ss}"
                : $"最早已通关存档 {clear.ToLocalTime():yyyy-MM-dd HH:mm}"
            : "";
        var activity = played is double seconds ? $"本周目累计游玩 {PlayDuration(Math.Floor(seconds))}" : "";
        JourneyTimeEvidence.Text = string.Join("　·　", new[] { evidence, activity }.Where(t => t.Length > 0));
    }
    private static string PlayDuration(double seconds) =>
        $"{Math.Floor(seconds / 3600):0} 小时 {Math.Floor(seconds / 60) % 60:00} 分 {seconds % 60:00} 秒";
    private void ToggleCollection(object sender, RoutedEventArgs e)
    {
        bool open = CollectionDetail.Visibility != Visibility.Visible;
        CollectionDetail.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        CollectionLink.Content = open ? "收起收集明细　⌃" : "查看收集明细　⌄";
    }
}
