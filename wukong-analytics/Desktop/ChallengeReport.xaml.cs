using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Wukong.Desktop;

internal record RefightDifficultyRow(string Name, string Attempts, string Fastest);
internal record ChallengeRow(string Title, string Description, string[] Battles,
    string? Chapter = null, RefightDifficultyRow[]? Difficulties = null);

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
            ChallengeSummary.Text = groups == null ? "" : $"存档列出 {groups.Length} 组　·　已通关 {groups.Count(g => g.Passed)} 组";
            ChallengeList.ItemsSource = groups?.OrderBy(g => g.Id).Select(g => new ChallengeRow(ContinuousGroupName(g.Id),
                string.Join("　·　", new[] {g.Passed ? "已通关" : "无通关标记", g.Count is long c ? $"挑战 {c} 次" : null,
                    FastestSave(g.Best, "最快整组用时")}.OfType<string>()),
                BattleLines(g.Best))).ToArray();
            return;
        }
        var bosses = progress?.Refights;
        var played = bosses?.Where(b => b.HighestPassed > 0 || b.Best.Length > 0 || b.Counts.Any(s => s.Count > 0))
            .OrderBy(b => RefightNames.Chapter(b.Id)).ThenBy(b => b.Id).ToArray() ?? [];
        ChallengeSummary.Text = bosses == null ? "" : $"存档列出 {bosses.Length} 位对手　·　有战绩 {played.Length} 位";
        var rows = played.Select(b => new ChallengeRow(RefightNames.Find(b.Id) ?? $"复战对手 {b.Id}",
            b.HighestPassed > 0 ? $"最高通过：{DifficultyName(b.HighestPassed)}" : "", BattleLines(b.Best, showDifficulty: true),
            RefightChapterName(b.Id), RefightDifficulties.Select((name, i) => DifficultyStats(b, i + 1, name)).ToArray())).ToArray();
        var chapters = new ListCollectionView(rows);
        chapters.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ChallengeRow.Chapter)));
        ChallengeList.ItemsSource = chapters;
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
        return new(name, count is long attempts ? $"总次数 {attempts:N0} 次" : "总次数 —",
            fastest is double seconds ? $"最快 {seconds:0.00} 秒" : "最快 —");
    }

    private static string DifficultyName(long? difficulty) => difficulty switch
    {
        >= 1 and <= 3 => RefightDifficulties[(int)difficulty.Value - 1],
        > 0 => $"难度 {difficulty}",
        _ => "难度未记录"
    };
    private static string? FastestSave(ChallengeBattle[] records, string label) =>
        records.Min(record => record.Seconds) is double seconds ? $"{label} {seconds:0.00} 秒" : null;

    private static string[] BattleLines(ChallengeBattle[] records, bool showDifficulty = false) =>
        records.OrderByDescending(r => r.SavedAt).Select(r =>
        string.Join("　·　", new[] { r.BattleId is ulong id ? $"战绩 #{id}" : "已保存战绩",
            showDifficulty ? DifficultyName(r.Difficulty) : null,
            r.Seconds is double sec ? $"{sec:0.00} 秒" : null,
            r.Damage is double dmg ? $"总伤害 {dmg:N0}" : null,
            r.HighestDamage is double hit ? $"最高单次 {hit:N0}" : null,
            r.DamageTaken is double taken ? $"承伤 {taken:N0}" : null
        }.OfType<string>())).ToArray();
}
