using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// A 128-bit sector membership mask, serialized as a plain JSON number so saves written before
// the catalog reached 100 sectors keep their original bit values.
[JsonConverter(typeof(SectorMaskJsonConverter))]
public readonly record struct SectorMask(ulong Low, ulong High)
{
    public bool IsZero => (Low | High) == 0;
    public int Count => BitOperations.PopCount(Low) + BitOperations.PopCount(High);

    public bool Contains(int index)
    {
        if ((uint)index >= 128u) return false;
        return index < 64 ? (Low & (1UL << index)) != 0 : (High & (1UL << (index - 64))) != 0;
    }

    public SectorMask With(int index)
    {
        if ((uint)index >= 128u) return this;
        return index < 64 ? this with { Low = Low | (1UL << index) } : this with { High = High | (1UL << (index - 64)) };
    }

    public SectorMask Without(int index)
    {
        if ((uint)index >= 128u) return this;
        return index < 64 ? this with { Low = Low & ~(1UL << index) } : this with { High = High & ~(1UL << (index - 64)) };
    }

    public int LowestIndex => Low != 0 ? BitOperations.TrailingZeroCount(Low) : 64 + BitOperations.TrailingZeroCount(High);

    public static SectorMask Bit(int index) => default(SectorMask).With(index);

    public static SectorMask operator |(SectorMask a, SectorMask b) => new(a.Low | b.Low, a.High | b.High);
    public static SectorMask operator &(SectorMask a, SectorMask b) => new(a.Low & b.Low, a.High & b.High);
    public static SectorMask operator ^(SectorMask a, SectorMask b) => new(a.Low ^ b.Low, a.High ^ b.High);
    public static SectorMask operator ~(SectorMask a) => new(~a.Low, ~a.High);

    public static implicit operator SectorMask(int value) =>
        value >= 0 ? new((uint)value, 0) : new(unchecked((ulong)(long)value), ulong.MaxValue);
    public static implicit operator SectorMask(uint value) => new(value, 0);
    public static implicit operator SectorMask(long value) =>
        value >= 0 ? new((ulong)value, 0) : new(unchecked((ulong)value), ulong.MaxValue);
    public static implicit operator SectorMask(ulong value) => new(value, 0);

    internal UInt128 ToUInt128() => ((UInt128)High << 64) | Low;
    internal static SectorMask FromUInt128(UInt128 value) =>
        new((ulong)value, (ulong)(value >> 64));

    public override string ToString() => ToUInt128().ToString(CultureInfo.InvariantCulture);
}

public sealed class SectorMaskJsonConverter : JsonConverter<SectorMask>
{
    public override SectorMask Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString();
            return UInt128.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                ? SectorMask.FromUInt128(parsed) : default;
        }
        if (reader.TokenType != JsonTokenType.Number)
        {
            using var _ = JsonDocument.ParseValue(ref reader);
            return default;
        }
        using var document = JsonDocument.ParseValue(ref reader);
        var raw = document.RootElement.GetRawText();
        return UInt128.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? SectorMask.FromUInt128(value) : default;
    }

    public override void Write(Utf8JsonWriter writer, SectorMask value, JsonSerializerOptions options) =>
        writer.WriteRawValue(value.ToString(), skipInputValidation: true);
}
