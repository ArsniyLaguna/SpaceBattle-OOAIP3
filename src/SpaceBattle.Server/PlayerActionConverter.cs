using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpaceBattle.Server;

// JsonStringEnumConverter допускает объединение имён через запятую даже для enum без Flags.
internal sealed class PlayerActionConverter : JsonConverter<PlayerAction>
{
    private static readonly Dictionary<string, PlayerAction> Actions =
        Enum.GetValues<PlayerAction>().ToDictionary(action => action.ToString(), StringComparer.OrdinalIgnoreCase);

    public override PlayerAction Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && Actions.TryGetValue(reader.GetString()!, out var action)
            ? action : throw new JsonException("Expected one action name");

    public override void Write(Utf8JsonWriter writer, PlayerAction value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
