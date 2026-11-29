namespace Wukong;

internal record JourneyPlayTime(long Number, double Seconds)
{
    // ArchiveB1.RoleStaticsData.HistoryStatics stores a separate clock for each journey.
    public static JourneyPlayTime[]? Read(Message? stats) => stats?.Children(2)
        .Select(row => (Number: row.Integer(1), Seconds: row.Seconds(2)))
        .Where(row => row.Number > 0 && row.Seconds.HasValue)
        .GroupBy(row => row.Number!.Value).Where(g => g.Count() == 1)
        .Select(g => new JourneyPlayTime(g.Key, g.Single().Seconds!.Value)).ToArray();
}

internal record JourneyMap(long Number, DateTimeOffset? Saved, long[]? Shrines, long[]? Meditations,
    bool? GameCompleted = null, double? PlayedSeconds = null,
    TimeEntry[]? ChapterTimes = null, ChapterDeath[]? ChapterDeaths = null)
{
    public static JourneyMap? From(Result? result) =>
        result?.Details?.Extended is { Journey: > 0 and var number } progress
            ? new(number, result.Header?.Saved, progress.RebirthPoints, result.Details.MeditationIds,
                progress.GameCompleted, progress.JourneyPlayTimes?.FirstOrDefault(t => t.Number == number)?.Seconds,
                result.Details.ChapterTimes?.Where(t => t.GroupId == number).ToArray(), progress.ChapterDeaths)
            : null;
}

internal record JourneyCompletion(bool? Cleared, DateTimeOffset? BeforeClear, DateTimeOffset? FirstClearedSave,
    double? LowerSeconds, double? UpperSeconds)
{
    public static JourneyCompletion From(JourneyMap latest, IEnumerable<JourneyMap> snapshots)
    {
        if (latest.GameCompleted != true || latest.Saved == null)
            return new(latest.GameCompleted, null, null, null, null);

        var dated = snapshots.Append(latest)
            .Where(m => m.Saved <= latest.Saved && m.GameCompleted.HasValue)
            .GroupBy(m => m.Saved!.Value).OrderBy(g => g.Key).ToArray();
        // Conflicting timestamps or a restored pre-clear save break the observed chronology.
        var firstCleared = dated.Reverse().TakeWhile(g => g.All(m => m.GameCompleted == true)).LastOrDefault();
        if (firstCleared == null) return new(true, null, null, null, null);

        var previous = dated.LastOrDefault(g => g.Key < firstCleared.Key);
        bool knownUncleared = previous != null && previous.All(m => m.GameCompleted == false);
        double? upper = ObservedSeconds(firstCleared);
        double? lower = knownUncleared ? ObservedSeconds(previous!) : null;
        if (lower > upper) (lower, upper) = (null, null);
        return new(true, knownUncleared ? previous!.Key : null, firstCleared.Key, lower, upper);

        static double? ObservedSeconds(IEnumerable<JourneyMap> sameTime)
        {
            var values = sameTime.Select(m => m.PlayedSeconds).OfType<double>().Distinct().ToArray();
            return values.Length == 1 ? values[0] : null;
        }
    }
}
