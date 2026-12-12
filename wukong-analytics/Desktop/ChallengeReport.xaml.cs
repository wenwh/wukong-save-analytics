using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Wukong.Desktop;

internal record RefightDifficultyRow(string Name, long? Attempts, double? Fastest);
internal record ContinuousStats(bool Passed, long? Attempts, double? Fastest);
internal record BattleRow(string Label, string? Difficulty, double? Seconds, double? Damage, double? HighestDamage, double? DamageTaken);
internal record ChallengeRow(string Title, BattleRow[] Battles, string? Chapter = null, string? HighestPassed = null,
    RefightDifficultyRow[]? Difficulties = null, ContinuousStats? Group = null);

public partial class ChallengeReport : UserControl
{
    private static readonly string[] RefightDifficulties = ["行者", "入圣", "齐天"];
    private ExtendedProgress? progress;

    public ChallengeReport() => InitializeComponent();

    internal void Show(ExtendedProgress? value)
    {
        progress = value;
        RenderChallenges();
    }

    private void SelectChallenge(object sender, RoutedEventArgs e) => RenderChallenges();
    private void RenderChallenges()
    {
        if (ChallengeList == null) return;
        if (ContinuousTab.IsChecked == true)
        {
            var groups = progress?.ContinuousFights;
            SetSummary("已通关", groups?.Count(g => g.Passed) ?? 0, groups?.Length, "组");
            EmptyMessage.Text = "暂无连战记录";
            ChallengeList.ItemsSource = groups?.OrderBy(g => g.Id).Select(g => new ChallengeRow(
                ContinuousGroupName(g.Id), BattleRows(g.Best),
                Group: new ContinuousStats(g.Passed, g.Count, g.Best.Min(r => r.Seconds)))).ToArray();
            return;
        }
        var bosses = progress?.Refights;
        var played = bosses?.Where(b => b.HighestPassed > 0 || b.Best.Length > 0 || b.Counts.Any(s => s.Count > 0))
            .OrderBy(b => RefightNames.Chapter(b.Id)).ThenBy(b => b.Id).ToArray() ?? [];
        SetSummary("有战绩", played.Length, bosses?.Length, "位对手");
        EmptyMessage.Text = "暂无复战记录";
        var rows = played.Select(b => new ChallengeRow(RefightNames.Find(b.Id) ?? $"复战对手 {b.Id}",
            BattleRows(b.Best, showDifficulty: true), RefightChapterName(b.Id),
            b.HighestPassed > 0 ? DifficultyName(b.HighestPassed) : null,
            RefightDifficulties.Select((name, i) => DifficultyStats(b, i + 1, name)).ToArray())).ToArray();
        var chapters = new ListCollectionView(rows);
        chapters.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ChallengeRow.Chapter)));
        ChallengeList.ItemsSource = chapters;
    }

    private void SetSummary(string label, int count, int? total, string unit)
    {
        SummaryPanel.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
        SummaryLabel.Text = label + " ";
        SummaryCount.Text = count.ToString();
        SummaryTotal.Text = $" / {total} {unit}";
        SummaryProgress.Value = total > 0 ? (double)count / total.Value : 0;
    }

    // Group IDs from the nine BossRushIterations cases in WeGame build 23831.
    private static string ContinuousGroupName(long id) => id switch
    {
        1 => "三虎",
        2 => "四僧",
        3 => "四渎龙神",
        4 => "六健将",
        5 => "蛰虫始振",
        6 => "万样骁凶",
        7 => "心猿",
        8 => "梅山故人",
        9 => "六根一性",
        _ => $"连战组 {id}"
    };

    private static string RefightChapterName(long id) => RefightNames.Chapter(id) is <= 6 and var chapter
        ? ArchiveReport.ChapterNames[chapter - 1] : "未归类";

    private static RefightDifficultyRow DifficultyStats(RefightBoss boss, long difficulty, string name)
    {
        var count = boss.Counts.FirstOrDefault(value => value.Difficulty == difficulty)?.Count;
        var fastest = boss.Best.Where(record => record.Difficulty == difficulty).Min(record => record.Seconds);
        return new(name, count, fastest);
    }

    private static string DifficultyName(long? difficulty) => difficulty switch
    {
        >= 1 and <= 3 => RefightDifficulties[(int)difficulty.Value - 1],
        > 0 => $"难度 {difficulty}",
        _ => "难度未记录"
    };

    private static BattleRow[] BattleRows(ChallengeBattle[] records, bool showDifficulty = false) =>
        records.OrderByDescending(r => r.SavedAt).Select(r => new BattleRow(
            r.BattleId is ulong id ? $"#{id}" : "已保存战绩", showDifficulty ? DifficultyName(r.Difficulty) : null,
            r.Seconds, r.Damage, r.HighestDamage, r.DamageTaken)).ToArray();
}
