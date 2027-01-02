using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpaceBattle.Server;

// JsonStringEnumConverter допускает объединение имён через запятую даже для enum без Flags.
internal sealed class SingleNameConverter<T> : JsonConverter<T> where T : struct, Enum
{
    private static readonly Dictionary<string, T> Names =
        Enum.GetValues<T>().ToDictionary(value => value.ToString(), StringComparer.OrdinalIgnoreCase);

    public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && Names.TryGetValue(reader.GetString()!, out var action)
            ? action : throw new JsonException("Expected one enum name");

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
