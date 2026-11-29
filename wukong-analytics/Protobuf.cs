using System.Buffers.Binary;

namespace Wukong;

// Only the mapped message paths are traversed. Other length-delimited fields remain opaque.
internal readonly record struct Field(int Number, int Wire, ulong Integer, ReadOnlyMemory<byte> Data);

internal sealed class Message(ReadOnlyMemory<byte> bytes)
{
    public IEnumerable<Field> Fields()
    {
        var offset = 0;
        while (offset < bytes.Length)
        {
            ulong tag = ReadVarint(ref offset);
            if (tag < 8 || tag >> 3 > 0x1fffffff) throw new InvalidDataException("Invalid protobuf tag.");
            var wire = (int)(tag & 7);
            var number = (int)(tag >> 3);
            if (wire == 0)
            {
                yield return new(number, wire, ReadVarint(ref offset), default);
                continue;
            }
            ulong length = wire switch
            {
                1 => 8,
                2 => ReadVarint(ref offset),
                5 => 4,
                _ => throw new InvalidDataException("Unexpected protobuf wire type.")
            };
            if (length > (ulong)(bytes.Length - offset)) throw new InvalidDataException("Truncated protobuf field.");
            var payload = bytes.Slice(offset, (int)length);
            offset += (int)length;
            yield return new(number, wire, 0, payload);
        }
    }

    private ulong ReadVarint(ref int offset)
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (offset == bytes.Length) break;
            byte next = bytes.Span[offset++];
            if (shift == 63 && next > 1) break;
            value |= (ulong)(next & 127) << shift;
            if (next < 128) return value;
        }
        throw new InvalidDataException("Invalid protobuf integer.");
    }

    public Field? One(int number, int wire)
    {
        Field? result = null;
        foreach (var field in Fields())
        {
            if (field.Number != number) continue;
            if (result.HasValue || field.Wire != wire) throw new InvalidDataException($"Unexpected field shape ({number}).");
            result = field;
        }
        return result;
    }

    public Message Child(int n) => new(One(n, 2)?.Data ?? throw new InvalidDataException($"Missing message ({n})."));
    public Message? OptionalChild(int n) => One(n, 2) is Field field ? new(field.Data) : null;
    public IEnumerable<Message> Children(int number)
    {
        foreach (var field in Fields().Where(f => f.Number == number))
        {
            if (field.Wire != 2) throw new InvalidDataException($"Invalid list entry ({number}).");
            yield return new Message(field.Data);
        }
    }
    public IEnumerable<long> Integers(int number)
    {
        foreach (var field in Fields().Where(f => f.Number == number))
        {
            if (field.Wire == 0) { yield return checked((long)field.Integer); continue; }
            if (field.Wire != 2) throw new InvalidDataException("Invalid repeated integer.");
            var packed = new Message(field.Data);
            int offset = 0;
            while (offset < field.Data.Length) yield return checked((long)packed.ReadVarint(ref offset));
        }
    }

    public string? DisplayText(int n)
    {
        try
        {
            if (One(n, 2)?.Data is not { Length: > 0 and <= 256 } value) return null;
            var text = new System.Text.UTF8Encoding(false, true).GetString(value.Span).Trim();
            return text.Length == 0 || text.Any(char.IsControl) ? null : text;
        }
        catch (Exception e) when (e is InvalidDataException or System.Text.DecoderFallbackException) { return null; }
    }
    public long? Integer(int n)
    {
        var value = One(n, 0)?.Integer;
        if (value > long.MaxValue) throw new InvalidDataException("Number outside supported range.");
        return (long?)value;
    }
    public double? Seconds(int n) => NonnegativeSingle(n);

    public double? NonnegativeSingle(int n)
    {
        if (One(n, 5) is not Field field) return null;
        var value = BinaryPrimitives.ReadSingleLittleEndian(field.Data.Span);
        if (!float.IsFinite(value) || value < 0) throw new InvalidDataException("数值无效");
        return value;
    }
}
