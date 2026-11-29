using System.Windows;
using System.Windows.Controls;

namespace Wukong.Desktop;

internal record DetailLine(string Label, string Value, string Extra = "");

public partial class DetailPanel : UserControl
{
    // Small offline catalogue of unambiguous item IDs. See README for the source.
    // Entries with conflicting names (e.g. 3216) deliberately remain unnamed.
    private static readonly Dictionary<long, string> ItemNames = new()
    {
        [3201]="甘草", [3202]="老山参", [3203]="漱玉花", [3204]="紫芝", [3205]="火铃草",
        [3206]="龙胆", [3207]="树珍珠", [3208]="交梨", [3209]="白僵", [3211]="千年人参",
        [3212]="猴头菌", [3214]="九叶灵芝草", [3217]="葛草根", [3218]="火枣",
        [3950]="绵纱", [3951]="蚕丝", [3952]="寒铁叶", [3953]="细金线", [3954]="虹霓云绦",
        [3958]="精石", [3959]="妖核", [3960]="镔铁砂", [3961]="金趁心", [3962]="先天锟钢"
    };
    private SaveDetails? data;
    public DetailPanel() { InitializeComponent(); ShowDetails(null); }

    internal void ShowDetails(SaveDetails? next)
    {
        data = next;
        static string Count(int? n) => n?.ToString("N0") ?? "";
        ItemTypes.Text = Count(data?.Items?.Count(i => i.Carried > 0 || i.Stored > 0));
        GearTypes.Text = Count(data?.Equipment?.Length);
        Talents.Text = Count(data?.Talents?.Where(t => t.Rank > 0).Select(t => t.Id).Distinct().Count());
        Meditations.Text = Count(data?.MeditationIds?.Length);
        Stock.Text = data?.Items is { } items ? string.Join("　", new[]
        {
            StockTotal("随身已记录", items.Select(i => i.Carried)),
            StockTotal("仓库已记录", items.Select(i => i.Stored))
        }.Where(text => text.Length > 0)) : "";
        RenderRows();
    }

    private void SwitchCategory(object sender, SelectionChangedEventArgs e) => RenderRows();
    private void ToggleRaw(object sender, RoutedEventArgs e) => RenderRows();

    private void RenderRows()
    {
        if (RawMode == null || Rows == null) return;
        var category = Category.SelectedIndex;
        DetailTitle.Text = category switch { 0 => "章节足迹", 1 => "关卡足迹", 2 => "随身行囊", 3 => "装备记录", 4 => "天赋修行", _ => "打坐足迹" };
        List<DetailLine> lines = [];
        bool raw = RawMode.IsChecked == true;
        string note = "";
        bool known = data != null;
        switch (category)
        {
            case 0: case 1:
                var unit = category == 0 ? "章节" : "关卡";
                var times = category == 0 ? data?.ChapterTimes : data?.LevelTimes;
                Head(raw ? unit + "编号" : "单条计时", raw ? "耗时" : "记录条数", raw ? "存档分组" : "合计耗时");
                if (times == null) { known = false; break; }
                if (raw)
                    lines.AddRange(times.OrderByDescending(t => t.Seconds).Select(t => new DetailLine(t.Id.ToString(), Duration(t.Seconds), t.GroupId?.ToString() ?? "")));
                else
                    foreach (var group in times.GroupBy(t => t.Seconds < 3600 ? 0 : t.Seconds < 3 * 3600 ? 1 : 2).OrderByDescending(g => g.Key))
                        lines.Add(new(group.Key switch { 0 => "不足 1 小时", 1 => "1 至不足 3 小时", _ => "3 小时及以上" }, $"{group.Count()} 条", Duration(group.Sum(t => t.Seconds))));
                if (times.Length > 0)
                    note = $"{unit}明细合计 {Duration(times.Sum(t => t.Seconds))}，最长一条为 {Duration(times.Max(t => t.Seconds))}。只统计存档里单独计时的部分。";
                break;
            case 2:
                Head(raw ? "道具编号" : "道具名称", "随身", "仓库");
                if (data?.Items is not { } items) { known = false; break; }
                var held = items.Where(i => i.Carried > 0 || i.Stored > 0).ToArray();
                if (raw)
                    lines.AddRange(items.Select(i => new DetailLine(i.Id.ToString(), Qty(i.Carried), Qty(i.Stored))));
                else
                {
                    lines.AddRange(held.Where(i => ItemNames.ContainsKey(i.Id)).OrderByDescending(i => i.Carried)
                        .Select(i => new DetailLine(ItemNames[i.Id], Qty(i.Carried), Qty(i.Stored))));
                    var unnamed = held.Where(i => !ItemNames.ContainsKey(i.Id)).ToArray();
                    if (unnamed.Length > 0) lines.Add(new($"名称待核对（{unnamed.Length} 种）", TotalQty(unnamed.Select(i => i.Carried)), TotalQty(unnamed.Select(i => i.Stored))));
                }
                note = $"已确认持有 {held.Length} 种。共读到 {items.Length} 种道具记录。";
                break;
            case 3:
                Head(raw ? "装备编号" : "装备记录", raw ? "出现次数" : "种类数", "");
                if (data?.Equipment is not { } equipment) { known = false; break; }
                if (raw) lines.AddRange(equipment.Select(e => new DetailLine(e.Id.ToString(), $"{e.Records} 次")));
                else if (equipment.Length > 0)
                {
                    lines.Add(new("只出现一次", $"{equipment.Count(e => e.Records == 1)} 种"));
                    lines.Add(new("有重复记录", $"{equipment.Count(e => e.Records > 1)} 种"));
                }
                note = $"存档中记了 {equipment.Sum(e => (long)e.Records)} 条装备记录，相同装备合并后有 {equipment.Length} 种。";
                break;
            case 4:
                Head(raw ? "天赋编号" : "已点到", raw ? "天赋等级" : "天赋数量", "");
                if (data?.Talents is not { } talents) { known = false; break; }
                if (raw) lines.AddRange(talents.Select(t => new DetailLine(t.Id.ToString(), t.Rank is long rank ? $"{rank} 级" : "")));
                else
                {
                    var active = talents.GroupBy(t => t.Id).Select(g => g.Max(t => t.Rank)).Where(rank => rank > 0).ToArray();
                    lines.AddRange(active.GroupBy(rank => rank).OrderByDescending(g => g.Key).Select(g => new DetailLine($"{g.Key} 级", $"{g.Count()} 项")));
                    note = $"共有 {active.Length} 项天赋已经加点，其中 {active.Count(rank => rank > 1)} 项达到 2 级或以上。";
                }
                break;
            default:
                Head(raw ? "打坐点编号" : "打坐足迹", raw ? "" : "数量", "");
                if (data?.MeditationIds is not { } points) { known = false; break; }
                if (raw) lines.AddRange(points.Select(id => new DetailLine(id.ToString(), "")));
                else if (points.Length > 0) lines.Add(new("记录过的不同地点", $"{points.Length} 处"));
                note = "同一地点只计一次。具体地名尚待核对。";
                break;
        }
        Rows.ItemsSource = lines;
        Footnote.Text = !known ? "此存档暂无可读取的这项数据。" : lines.Count == 0 && string.IsNullOrEmpty(note)
            ? "此存档没有相关记录。" : note;
    }

    private void Head(string name, string value, string extra) => (KeyTitle.Text, ValueTitle.Text, ExtraTitle.Text) = (name, value, extra);
    private static string Qty(long? value) => value is long n ? $"{n:N0} 件" : "";
    private static string TotalQty(IEnumerable<long?> quantities)
    {
        var amounts = quantities.ToArray();
        return amounts.All(n => n.HasValue) ? $"{amounts.Sum(n => (decimal)n!.Value):N0} 件" : "";
    }
    private static string StockTotal(string label, IEnumerable<long?> quantities)
    {
        var known = quantities.OfType<long>().ToArray();
        return known.Length == 0 ? "" : $"{label} {known.Sum(n => (decimal)n):N0} 件";
    }
    private static string Duration(double seconds) => seconds >= 3600
        ? $"{Math.Floor(seconds / 3600):0}时{Math.Floor(seconds / 60) % 60:00}分"
        : $"{Math.Floor(seconds / 60):0}分{Math.Floor(seconds) % 60:00}秒";
}
