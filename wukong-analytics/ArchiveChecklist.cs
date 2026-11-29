using System.Text.Json.Serialization;

namespace Wukong;

// The lists describe the supported game's base collection checklist, not every DLC/bonus item.
// Sources and the distinction between a bag record and an unlock are documented in README.
internal record Completion(int Found, int Total)
{
    [JsonIgnore] public string Fraction => $"{Found} / {Total}";
    [JsonIgnore] public string Percent => $"{100d * Found / Total:0}%";
}

internal record JournalSummary(int Entries, int? CompletedPortraits, int? Stories, int? ReadPortraits,
    Dictionary<string,Completion?> Groups);
internal record ChecklistReport(Dictionary<string, Completion?> Collections, Dictionary<string, Completion?> Arts,
    Completion? ArtsTotal, Completion?[] ChapterMeditations, Dictionary<string,int?> RecordedCounts,
    ShrineChapter[] ShrineChapters, JournalSummary? Journal, Completion? CollectionTotal);

internal static class ArchiveChecklist
{
    private static readonly long[] Vessels = [19001, 19002, 19004, 19005];
    private static readonly long[] Curios = Enumerable.Range(16001, 37).Where(id => id != 16008).Select(id => (long)id).ToArray();
    private static readonly long[] Soaks = Enumerable.Range(2301, 27).Select(id => (long)id).ToArray();
    private static readonly long[] Seeds = [6001, 6002, 6003, 6004, 6005, 6006, 6007, 6012, 6015, 6016, 6017, 6018];
    private static readonly long[][] GourdFamilies =
        [[18001,18002,18003,18004,18005,18006,18010],[18007],[18008,18016],[18011],[18012],[18013],[18014],[18015],[18017]];
    private static readonly long[][] WineFamilies =
        [[2007,2021],[2008,2010],[2009],[2011],[2012],[2019],[2020],[2022],[2023]];
    public static readonly long[][] MeditationPoints =
    [
        [1004, 1006, 1007], [2001, 2002, 2003, 2004, 2005, 2006], [3001, 3002, 3003, 3004, 3005],
        [4001, 4002, 4003, 4004, 4005, 4006], [5001, 5002, 5003, 5004], []
    ];
    public static readonly (string Group, long[] Ids, string[] Names)[] Arts =
    [
        ("奇术", [5101, 5102, 5103], ["定身法", "安身法", "禁字法"]),
        ("身法", [5201, 5202], ["聚形散气", "铜头铁臂"]),
        ("毫毛", [5301, 5302], ["身外身法", "救命毫毛"]),
        ("变化", [5001,5004,5006,5008,5014,5016,5017,5018,5019,5024], [])
    ];

    public static Completion? Match(IEnumerable<long>? records, long[] checklist)
    {
        if (records == null || checklist.Length == 0) return null;
        var seen = records.ToHashSet();
        return new(checklist.Count(seen.Contains), checklist.Length);
    }

    public static Dictionary<string, Completion?> Collections(SaveDetails? data)
    {
        var gear = data?.Equipment?.Select(item => item.Id);
        var items = data?.Items;
        // For a soak entry without an explicit positive or zero quantity, the total is unknown.
        var soakAmountsKnown = items != null && items.Where(i => Soaks.Contains(i.Id))
            .All(i => i.Carried > 0 || i.Stored > 0 || i.Carried == 0 && i.Stored == 0);
        var held = soakAmountsKnown ? items!.Where(i => i.Carried > 0 || i.Stored > 0).Select(i => i.Id) : null;
        var requirements = data?.Extended?.Requirements?.ToDictionary(r => r.Id) ?? [];
        var spirit = requirements.GetValueOrDefault(81057);
        var wines = data?.Extended?.Wines;
        var wineIds = wines?.Concat(requirements.GetValueOrDefault(81064)?.Matched ?? []).ToHashSet();
        var knownWines = WineFamilies.SelectMany(f => f).ToHashSet();
        var result = new Dictionary<string, Completion?>
        {
            ["法宝"] = Match(gear, Vessels),
            ["珍玩"] = Match(gear, Curios),
            ["泡酒物"] = Match(held, Soaks),
            // Seed records survive delivery to Chen Loong, even with no carried quantity.
            ["种子"] = Match(items?.Select(i => i.Id), Seeds),
            ["武器"] = Match(data?.Extended?.ActivatedWeapons, EquipmentCatalog.Weapons),
            ["精魄"] = spirit == null ? null : new(spirit.Matched.Length, spirit.Target),
            ["葫芦"] = EquipmentCatalog.OwnedFamilies(gear?.Concat(requirements.GetValueOrDefault(81076)?.Matched ?? []), GourdFamilies),
            ["酒"] = wineIds != null && wineIds.IsSubsetOf(knownWines) ? EquipmentCatalog.OwnedFamilies(wineIds, WineFamilies) : null
        };
        foreach (var category in EquipmentCatalog.Armor)
            result[category.Key] = EquipmentCatalog.OwnedFamilies(gear?.Concat(requirements.GetValueOrDefault(81079)?.Matched ?? []), category.Value);
        return result;
    }

    private static JournalSummary? Journal(ExtendedProgress? progress)
    {
        if (progress?.Journal is not { } cards) return null;
        var finished = cards.Where(c => c.PortraitStage == 1).Select(c => c.Id).ToHashSet();
        Dictionary<string,Completion?> groups = [];
        foreach (var (name,id) in new[] { ("小妖",7401), ("头目",7402), ("妖王",7403), ("人物",7404) })
        {
            var list = progress.Requirements?.FirstOrDefault(r => r.Id == id);
            groups[name] = list != null && list.Matched.All(finished.Contains) ? new(list.Matched.Length, list.Target) : null;
        }
        return new(cards.Length,
            cards.All(c => c.PortraitStage is 0 or 1) ? cards.Count(c => c.PortraitStage == 1) : null,
            cards.All(c => c.StoryStage is >= 0 and <= 5) ? cards.Count(c => c.StoryStage > 0) : null,
            cards.All(c => c.PortraitRead.HasValue) ? cards.Count(c => c.PortraitRead == true) : null, groups);
    }

    public static ChecklistReport Build(SaveDetails data)
    {
        var collections = Collections(data);
        var total = collections.Count == 12 && collections.Values.All(c => c != null)
            ? new Completion(collections.Values.Sum(c => c!.Found), collections.Values.Sum(c => c!.Total)) : null;
        return new(collections,
        Arts.ToDictionary(g => g.Group, g => Match(data.SpellIds, g.Ids)),
        Match(data.SpellIds, Arts.SelectMany(g => g.Ids).ToArray()),
        MeditationPoints.Select(group => Match(data.MeditationIds, group)).ToArray(),
        new() { ["精魄"] = data.Extended?.Spirits?.Length, ["酒"] = data.Extended?.Wines?.Length,
            ["葫芦"] = data.Equipment?.Select(e => e.Id).Distinct().Count(EquipmentCatalog.Gourds.Contains) },
        ShrineCatalog.Match(data.Extended?.RebirthPoints), Journal(data.Extended), total);
    }
}
