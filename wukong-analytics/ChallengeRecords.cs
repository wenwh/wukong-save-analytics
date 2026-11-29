namespace Wukong;

internal record ChallengeBattle(ulong? BattleId, long? SavedAt, double? Seconds,
    double? Damage, double? HighestDamage, double? DamageTaken, long? Difficulty = null);
internal record DifficultyCount(long Difficulty, long Count);
internal record RefightBoss(long Id, long? HighestPassed, DifficultyCount[] Counts, ChallengeBattle[] Best);
internal record ContinuousGroup(long Id, bool Passed, long? Count, ChallengeBattle[] Best);

internal static class ChallengeRecords
{
    // ArchiveB1.RoleBossRush in the WeGame 23831 slot schema.
    public static RefightBoss[]? Refights(Message role) =>
        role.OptionalChild(17)?.OptionalChild(1)?.Children(1).Select(row =>
            new RefightBoss(Id(row), row.Integer(2), row.Children(6)
                .Select(stat => new DifficultyCount(Id(stat), stat.Integer(2) ?? 0))
                .OrderBy(s => s.Difficulty).ToArray(), Best(row, refight: true))).ToArray();

    public static ContinuousGroup[]? Groups(Message role) =>
        role.OptionalChild(17)?.OptionalChild(2)?.Children(1).Select(row =>
            new ContinuousGroup(Id(row), row.Integer(2) == 1, row.Integer(6), Best(row))).ToArray();

    private static long Id(Message row) => row.Integer(1) is > 0 and var id
        ? id : throw new InvalidDataException("挑战记录缺少编号");

    private static ChallengeBattle[] Best(Message parent, bool refight = false) => parent.Children(4).Select(record =>
    {
        var data = record.Child(2);
        var damage = data.OptionalChild(8);
        // Refight stores EReChallengeLevel in BossRushBattleData.Score (field 2).
        return new ChallengeBattle(record.One(1, 0)?.Integer, data.Integer(5), data.Seconds(1),
            damage?.NonnegativeSingle(1), damage?.NonnegativeSingle(2), damage?.NonnegativeSingle(4),
            refight ? data.Integer(2) : null);
    }).ToArray();
}
