using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Automation;

namespace Wukong.Desktop;

public sealed class TrendChart : FrameworkElement
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(209, 193, 171));
    private static readonly Brush GridLine = new SolidColorBrush(Color.FromRgb(75, 63, 53));
    private static readonly Brush Series = new SolidColorBrush(Color.FromRgb(217, 177, 115));
    private readonly Typeface font = new("Segoe UI, Microsoft YaHei UI");
    private IReadOnlyList<HistoryEntry> rows = [];
    private int metric;

    internal void SetSeries(IReadOnlyList<HistoryEntry> entries, int selected)
    {
        rows = entries.TakeLast(120).ToArray();
        metric = selected;
        AutomationProperties.SetName(this, $"{MetricLabel()}趋势，{rows.Count} 份快照");
        InvalidateVisual();
    }

    private string MetricLabel() => metric switch { 1 => "灵蕴", 2 => "累计经验", 3 => "游玩小时", _ => "等级" };
    private double? Value(HistoryEntry r) => metric switch
    {
        1 => r.Stats.Will, 2 => r.Stats.TotalExperience, 3 => r.Stats.PlayTimeSeconds / 3600d, _ => r.Stats.Level
    };

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 100 || h < 70) return;
        var data = rows.Where(r => r.Saved.HasValue).ToArray();
        var known = data.Where(r => Value(r).HasValue).ToArray();
        var pen = new Pen(GridLine, 1);
        var top = 14d;
        var bottom = h - 25;
        var right = w - 14;
        FormattedText Text(string text) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font, 11, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (known.Length == 0)
        {
            dc.DrawLine(pen, new(10, bottom), new(right, bottom));
            var label = Text(rows.Count == 0 ? "暂无存档记录" : "本组快照缺少时间或指标值");
            dc.DrawText(label, new((w - label.Width) / 2, (h - label.Height) / 2));
            return;
        }

        double low = known.Min(r => Value(r)!.Value);
        double high = known.Max(r => Value(r)!.Value);
        var padding = high == low ? Math.Max(1, Math.Abs(low) * .025) : (high - low) * .08;
        high = Math.Ceiling(high + padding);
        low = Math.Max(0, Math.Floor(low - padding));
        string Axis(double v) => v.ToString(metric == 3 ? "N1" : "N0", CultureInfo.CurrentCulture);
        double left = Text(Axis(high)).Width + 12;
        if (right <= left) return;
        for (int i = 0; i <= 2; i++)
        {
            var y = top + (bottom - top) * i / 2;
            var tick = Text(Axis(high - (high - low) * i / 2));
            dc.DrawText(tick, new(left - tick.Width - 8, y - tick.Height / 2));
            dc.DrawLine(pen, new(left, y), new(right, y));
        }
        var start = data[0].Saved!.Value;
        var end = data[^1].Saved!.Value;
        var total = (end - start).TotalSeconds;
        Point? last = null;
        var line = new Pen(Series, 2);
        foreach (var row in data)
        {
            if (Value(row) is not double current) { last = null; continue; }
            var x = total == 0 ? (left + right) / 2 : left + (right - left) * (row.Saved!.Value - start).TotalSeconds / total;
            var point = new Point(x, bottom - (bottom - top) * (current - low) / (high - low));
            if (last.HasValue) dc.DrawLine(line, last.Value, point);
            if (known.Length <= 32 || row == known[^1]) dc.DrawEllipse(Brushes.FloralWhite, line, point, 3.5, 3.5);
            last = point;
        }
        string Date(DateTimeOffset t) => t.ToLocalTime().ToString(total > 86400 ? "yyyy-MM-dd" : "MM-dd HH:mm:ss");
        var first = Text(Date(start));
        if (total == 0) dc.DrawText(first, new((left + right - first.Width) / 2, bottom + 5));
        else
        {
            dc.DrawText(first, new(left, bottom + 5));
            var final = Text(Date(end));
            dc.DrawText(final, new(right - final.Width, bottom + 5));
        }
    }
}
