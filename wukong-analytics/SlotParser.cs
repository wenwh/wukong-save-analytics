using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Wukong;

internal record Statistics(long Level, long? Will, long? Experience, long? TotalExperience, long? UnspentSparks, double? PlayTimeSeconds);
internal record ArchiveHeader(long? ProtocolTag, long? CreatedBuild, long? SavedBuild, DateTimeOffset? Created, DateTimeOffset? Saved, string? ArchiveKey, string? PlatformId = null, string? RoleName = null);
internal record Result(string Status, string ParserVersion, string? Reason, ArchiveHeader? Header = null, Statistics? Stats = null, SaveDetails? Details = null)
{
    public ChecklistReport? Checklist => Details == null ? null : ArchiveChecklist.Build(Details);
}
internal interface ISaveParser { Result Parse(string fileName, Stream snapshot); }

internal sealed class SlotParser : ISaveParser
{
    public const string Version = "wegame-slot-8";
    private const int MaxBytes = 32 * 1024 * 1024;
    private static readonly byte[] XorKey = Convert.FromHexString("7B5CDA913EFCDA37");

    public Result Parse(string fileName, Stream snapshot)
    {
        var parts = fileName.Split('.');
        if (parts.Length != 3 || !parts[0].Equals("ArchiveSaveFile", StringComparison.OrdinalIgnoreCase)
            || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            || !parts[2].Equals("sav", StringComparison.OrdinalIgnoreCase))
            return new("unsupported", Version, "Only numbered character save slots are mapped.");
        if (snapshot.Length > MaxBytes) return new("unsupported", Version, "Snapshot exceeds the 32 MiB decoder limit.");
        var bytes = new byte[(int)snapshot.Length];
        snapshot.ReadExactly(bytes);
        try
        {
            var envelope = new Message(bytes);
            var info = envelope.Child(1);
            var protocol = info.Integer(7);
            var build = info.Integer(11);
            if (protocol != 14 || build != 23831)
                return new("unsupported", Version, $"Unverified protocol/build: {protocol}/{build}.");
            var header = new ArchiveHeader(protocol, info.Integer(10), build, Date(info.Integer(6)), Date(info.Integer(5)), ArchiveKey(info));
            var cipher = envelope.One(2, 2)?.Data ?? throw new InvalidDataException("Missing archive body.");
            var stored = info.One(1, 2)?.Data ?? throw new InvalidDataException("Missing archive checksum.");
            using var checksum = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            checksum.AppendData(cipher.Span);
            checksum.AppendData("lhx2tkh6lj1wj8jmrgs3k1xb2brusehx"u8);
            if (!Convert.ToHexString(checksum.GetHashAndReset()).Equals(Encoding.ASCII.GetString(stored.Span), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Archive body checksum mismatch.");
            if (info.Integer(8) != 1) return new("unsupported", Version, "Unverified encryption mode.", header);
            var plain = cipher.ToArray();
            for (int i = 0; i < plain.Length; i++) plain[i] ^= XorKey[i % XorKey.Length];
            var body = new Message(plain);
            var role = body.Child(1);
            var (stats, details) = ReadRole(body, role);
            header = header with { PlatformId = info.DisplayText(12), RoleName = role.Child(1).Child(1).DisplayText(2) };
            return new("decoded", Version, null, header, stats, details);
        }
        catch (InvalidDataException e) { return new("invalid", Version, e.Message); }
    }

    private static string? ArchiveKey(Message info)
    {
        var id = info.One(9, 2)?.Data;
        return id is { Length: > 0 } value ? Convert.ToHexString(SHA256.HashData(value.Span)) : null;
    }

    private static DateTimeOffset? Date(long? value)
    {
        if (value is null) return null;
        if (value > 253402300799) throw new InvalidDataException("Invalid archive timestamp.");
        return DateTimeOffset.FromUnixTimeSeconds(value.Value);
    }

    private static (Statistics, SaveDetails) ReadRole(Message body, Message role)
    {
        var cs = role.Child(1);
        var level = cs.Child(1).Integer(4) ?? throw new InvalidDataException("Missing level.");
        var actor = cs.Child(3);
        var progress = actor.Child(2);
        var bag = cs.Child(2);
        long? will = null;
        bool found = false;
        foreach (var field in bag.Fields().Where(f => f.Number == 1))
        {
            if (field.Wire != 2) throw new InvalidDataException("Invalid wallet.");
            var entry = new Message(field.Data);
            if (entry.Integer(1) != 1) continue;
            if (found) throw new InvalidDataException("Duplicate wallet entry.");
            found = true;
            will = entry.Integer(2);
        }
        var time = role.Child(2).Child(1);
        var stats = new Statistics(level, will, progress.Integer(1), progress.Integer(7), progress.Integer(2), time.Child(1).Seconds(2));
        return (stats, SaveDetails.Read(body, cs, bag, actor, progress, time));
    }
}

