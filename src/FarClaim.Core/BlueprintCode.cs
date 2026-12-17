using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Clipboard codes and plain files share a schema and the same import validation.
internal static class BlueprintCode
{
    private const string Prefix = "FC1-";
    internal static string Encode(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
        if (bytes.Length > Blueprint.Limit || !BrotliEncoder.TryCompress(bytes, buffer, out var length))
            throw new InvalidDataException("Blueprint too large.");
        return Prefix + Convert.ToBase64String(buffer, 0, length);
    }

    internal static string Decode(string text)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal)) return text;
        var bytes = new byte[Blueprint.Limit];
        var output = new byte[Blueprint.Limit];
        using var decoder = new BrotliDecoder();
        if (!Convert.TryFromBase64Chars(text.AsSpan(Prefix.Length), bytes, out var length) ||
            decoder.Decompress(bytes.AsSpan(0, length), output, out var consumed, out var written) != System.Buffers.OperationStatus.Done ||
            consumed != length)
            throw new InvalidDataException("Invalid or oversized blueprint code.");
        return Encoding.UTF8.GetString(output, 0, written);
    }
}

// Built-ins keep their names. A mod part also carries its source fingerprint to avoid
// reinterpreting an installed part as another pack's module at the same array index.
internal sealed class BlueprintModuleConverter : JsonConverter<Module>
{
    public override Module Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException();
        var name = reader.GetString();
        foreach (var part in Catalog.Modules)
            if (string.Equals(Name(part), name, StringComparison.OrdinalIgnoreCase)) return part;
        throw new JsonException("Unknown module or missing data mod.");
    }

    public override void Write(Utf8JsonWriter writer, Module part, JsonSerializerOptions options) =>
        writer.WriteStringValue(Name(part));

    private static string Name(Module part) => Enum.GetName(part) ??
        $"{Catalog.ActivePack?.Fingerprint}/{Catalog.Part(part).Name}";
}
