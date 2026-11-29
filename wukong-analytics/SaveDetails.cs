namespace Wukong;

internal record BagItem(long Id, long? Carried, long? Stored);
internal record RankedTalent(long Id, long? Rank);
internal record TimeEntry(long? GroupId, long Id, double Seconds);
internal record EquipmentEntry(long Id, int Records);

internal record SaveDetails(
    BagItem[]? Items, EquipmentEntry[]? Equipment, RankedTalent[]? Talents, long[]? MeditationIds,
    TimeEntry[]? ChapterTimes, TimeEntry[]? LevelTimes, string[] Warnings, long[]? SpellIds = null,
    ExtendedProgress? Extended = null)
{
    public static SaveDetails Read(Message body, Message cs, Message bag, Message actor, Message progress, Message time)
    {
        List<string> warnings = [];
        T[]? Section<T>(string label, Func<IEnumerable<T>> load)
        {
            try
            {
                var values = load().ToArray();
                return values.Length == 0 ? null : values;
            }
            catch (Exception error) when (error is InvalidDataException or OverflowException)
            {
                warnings.Add(label + "：" + error.Message);
                return null;
            }
        }

        var items = Section("普通道具", () => Messages(bag, 2)
            .Select(m => new BagItem(Id(m), m.Integer(2), m.Integer(3)))
            .GroupBy(i => i.Id).Select(g => new BagItem(g.Key, SumKnown(g.Select(i => i.Carried)), SumKnown(g.Select(i => i.Stored))))
            .OrderByDescending(i => i.Carried).ThenByDescending(i => i.Stored).ThenBy(i => i.Id));
        var equipment = Section("装备", () => Messages(bag, 3).Select(Id).GroupBy(id => id)
            .Select(g => new EquipmentEntry(g.Key, g.Count())).OrderBy(e => e.Id));
        var talents = Section("天赋", () => Messages(progress, 4)
            .Select(m => new RankedTalent(Id(m), m.Integer(2))).OrderByDescending(t => t.Rank).ThenBy(t => t.Id));
        var meditation = Section("打坐点", () => Messages(progress, 11).Select(Id).Distinct().Order());
        var chapters = Section("章节耗时", () => Times(time, 3));
        var levels = Section("关卡耗时", () => Times(time, 2));
        var spells = Section("神通", () => progress.Integers(3).Distinct().Order());
        var extended = ExtendedProgress.Read(body, cs, bag, actor, warnings);
        return new(items, equipment, talents, meditation, chapters, levels, warnings.ToArray(), spells, extended);
    }

    private static long? SumKnown(IEnumerable<long?> values)
    {
        long total = 0;
        foreach (var value in values)
        {
            if (value is null) return null;
            total = checked(total + value.Value);
        }
        return total;
    }

    private static long Id(Message message) => message.Integer(1) ?? throw new InvalidDataException("缺少编号");

    private static IEnumerable<Message> Messages(Message parent, int number)
    {
        foreach (var field in parent.Fields())
        {
            if (field.Number != number) continue;
            if (field.Wire != 2) throw new InvalidDataException($"字段 {number} 的结构未验证");
            yield return new Message(field.Data);
        }
    }

    private static IEnumerable<TimeEntry> Times(Message time, int number)
    {
        foreach (var batch in Messages(time, 3))
        {
            var groupId = batch.Integer(1);
            foreach (var item in Messages(batch, number))
                if (item.Seconds(2) is double seconds) yield return new(groupId, Id(item), seconds);
        }
    }
}
