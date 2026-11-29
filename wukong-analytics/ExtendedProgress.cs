namespace Wukong;

internal record WornItem(string Slot, long Id, long? Position = null);
internal record JournalCard(long Id, long? PortraitStage, long? StoryStage, bool? PortraitRead);
internal record RequirementList(long Id, long Kind, int Target, long[] Matched);
internal record ChapterDeath(long ChapterId, long? Count);
internal record ExtendedProgress(long? Journey, long? Deaths, long[]? ActivatedWeapons,
    long[]? Spirits, long[]? Wines, WornItem[]? Loadout, JournalCard[]? Journal, long[]? RebirthPoints, RequirementList[]? Requirements,
    RefightBoss[]? Refights = null, ContinuousGroup[]? ContinuousFights = null,
    bool? GameCompleted = null, JourneyPlayTime[]? JourneyPlayTimes = null, ChapterDeath[]? ChapterDeaths = null)
{
    // Verified against the serializers embedded in the WeGame build 23831 game image.
    public static ExtendedProgress Read(Message body, Message role, Message bag, Message actor, List<string> warnings)
    {
        T? Section<T>(string name, Func<T?> read) where T : class
        {
            try { return read(); }
            catch (Exception e) when (e is InvalidDataException or OverflowException)
            {
                warnings.Add(name + "：" + e.Message);
                return null;
            }
        }
        long? Number(string name, Func<long?> read)
        {
            try { return read(); }
            catch (InvalidDataException e) { warnings.Add(name + "：" + e.Message); return null; }
        }
        var journey = Number("轮回数", () => actor.Integer(3));
        var deaths = Number("死亡次数", () => body.OptionalChild(6)?.OptionalChild(1)?.OptionalChild(5)?.Integer(1));
        var weapons = Section("已激活武器", () => ArrayOrNull(bag.OptionalChild(6)?.Integers(3).Distinct()));
        var souls = Section("精魄", () => Ids(bag, 7));
        var wines = Section("酒", () => Ids(bag, 5));
        var shrines = Section("重生点", () => Ids(body.OptionalChild(6)?.OptionalChild(2)?.OptionalChild(3), 2));
        var journal = Section("影神图", () => ReadJournal(role.OptionalChild(8)));
        var worn = Section("配装", () => ReadLoadout(actor.OptionalChild(1)));
        var requirements = Section("收集成就", () => ReadRequirements(role.OptionalChild(10)));
        var refights = Section("复战", () => ChallengeRecords.Refights(role));
        var groups = Section("连战", () => ChallengeRecords.Groups(role));
        var completed = Number("主线通关", () => role.OptionalChild(11) is { } chapter ? chapter.Integer(3) ?? 0 : null);
        var times = Section("周目耗时", () => JourneyPlayTime.Read(body.OptionalChild(1)?.OptionalChild(2)?.OptionalChild(1)));
        var chapterDeaths = Section("章节死亡", () => ReadChapterDeaths(body.OptionalChild(6)?.OptionalChild(1)?.OptionalChild(5)));
        return new(journey, deaths, weapons, souls, wines, worn, journal, shrines, requirements, refights, groups,
            completed switch { 0 => false, 1 => true, _ => null }, times, chapterDeaths);
    }

    private static ChapterDeath[]? ReadChapterDeaths(Message? deathData)
    {
        // BGC_PlayerDeathData.ChapterDeathDict -> persistent DictDeltaMsgInt_Int(Key, optional Value).
        var entries = deathData?.Children(2).Select(row =>
            new ChapterDeath(row.Integer(1) ?? 0, row.Integer(2))).ToArray();
        if (entries == null) return null;
        if (entries.Any(e => e.ChapterId <= 0 || e.Count < 0) || entries.DistinctBy(e => e.ChapterId).Count() != entries.Length)
            throw new InvalidDataException("章节死亡记录无效或重复");
        return entries;
    }

    private static T[]? ArrayOrNull<T>(IEnumerable<T>? values) => values?.ToArray() is { Length: > 0 } arr ? arr : null;
    private static long? ValidId(long? id) => id is > 0 ? id : null;
    private static long[]? Ids(Message? parent, int field) =>
        ArrayOrNull(parent?.Children(field).Select(row => ValidId(row.Integer(1)) ??
            throw new InvalidDataException("缺少编号")).Distinct());

    private static RequirementList[]? ReadRequirements(Message? parent)
    {
        if (parent == null) return null;
        Dictionary<long,(long Kind, int Target)> supported = new()
        {
            [81057]=(8,54), [81064]=(3,8), [81076]=(1,9), [81079]=(1,71),
            [7401]=(10,90), [7402]=(10,55), [7403]=(10,26), [7404]=(10,32)
        };
        List<RequirementList> lists = [];
        foreach (var row in parent.Children(3))
        {
            var config = row.OptionalChild(1);
            if (config?.Integer(1) is not long id || !supported.TryGetValue(id, out var criterion)) continue;
            if (config.Integer(2) != criterion.Kind || config.Integer(4) != criterion.Target) continue;
            if (!row.Fields().Any(f => f.Number == 2)) continue;
            var ids = row.Integers(2).Distinct().ToArray();
            if (ids.Any(i => i <= 0) || ids.Length > criterion.Target ||
                row.Integer(3) == 1 && ids.Length != criterion.Target) continue;
            lists.Add(new(id, criterion.Kind, criterion.Target, ids));
        }
        // An ambiguous achievement cannot supply a checklist, while independent lists remain usable.
        return ArrayOrNull(lists.GroupBy(x => x.Id).Where(g => g.Count() == 1).Select(g => g.Single()));
    }

    private static JournalCard[]? ReadJournal(Message? parent)
    {
        var cards = ArrayOrNull(parent?.Children(1).Select(row =>
        {
            var portrait = row.OptionalChild(5);
            var story = row.OptionalChild(4);
            return new JournalCard(ValidId(row.Integer(1)) ?? throw new InvalidDataException("缺少条目编号"),
                portrait == null ? null : portrait.Integer(1) ?? 0,
                story == null ? null : story.Integer(1) ?? 0,
                portrait == null ? null : (portrait.Integer(2) ?? 0) != 0);
        }));
        if (cards != null && cards.DistinctBy(x => x.Id).Count() != cards.Length)
            throw new InvalidDataException("影神图编号重复");
        return cards;
    }

    private static WornItem[]? ReadLoadout(Message? wear)
    {
        if (wear == null) return null;
        string[] positions = ["头冠","衣甲","臂甲","腿甲","葫芦","武器","法宝"];
        List<WornItem> items = [];
        foreach (var row in wear.Children(1))
        {
            long pos = row.Integer(2) ?? 0; // EquipPosition.Head is the protocol's default.
            if (pos >= 0 && pos < positions.Length && ValidId(row.Integer(1)) is long id)
                items.Add(new(positions[pos], id));
        }
        if (ValidId(wear.Integer(6)) is long wine) items.Add(new("酒", wine));
        if (ValidId(wear.OptionalChild(9)?.Integer(1)) is long soul) items.Add(new("精魄", soul));
        if (wear.OptionalChild(10) is Message accessories)
            foreach (var row in accessories.Children(2))
                if (ValidId(row.Integer(1)) is long id) items.Add(new("珍玩", id, row.Integer(3) ?? 0));
        if (items.DistinctBy(x => (x.Slot, x.Position)).Count() != items.Count)
            throw new InvalidDataException("穿戴栏位重复");
        return ArrayOrNull(items);
    }
}
