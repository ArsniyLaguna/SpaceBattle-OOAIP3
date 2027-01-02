using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpaceBattle.Server;

public static class RoomDsl
{
    private static readonly Dictionary<string, Type> Fields = typeof(RoomRules).GetProperties()
        .ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name),
            p => Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType);

    public static object Menu(MatchRules rules, ServerOptions options) => new
    {
        sizes = options.TeamSizes,
        fields = Fields.Select(field => new
        {
            name = field.Key,
            value = typeof(MatchRules).GetProperty(char.ToUpperInvariant(field.Key[0]) + field.Key[1..])!.GetValue(rules) switch
            {
                Enum choice => choice.ToString(),
                var value => value
            },
            choices = field.Value.IsEnum ? Enum.GetNames(field.Value) : null,
            step = field.Value == typeof(double) ? 0.1 : 1
        }),
        options.MessageBytes,
        options.IdleSeconds
    };

    private static readonly Regex Number = new(@"\A-?(0|[1-9][0-9]*)(\.[0-9]+)?\z", RegexOptions.NonBacktracking);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static Request Parse(string text)
    {
        int? size = null;
        var values = new Dictionary<string, object>();
        foreach (var raw in text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var parts = raw.Split('=', StringSplitOptions.TrimEntries);
            if (parts.Length != 2) throw new FormatException();
            var key = parts[0];
            var value = parts[1];
            if (key == "size" && size == null && Number.IsMatch(value))
            {
                size = int.Parse(value, CultureInfo.InvariantCulture);
                continue;
            }
            if (!Fields.TryGetValue(key, out var type) || values.ContainsKey(key)) throw new FormatException();
            if (type.IsEnum && Enum.IsDefined(type, value))
                values.Add(key, Enum.Parse(type, value));
            else if (type == typeof(int) && Number.IsMatch(value))
                values.Add(key, int.Parse(value, CultureInfo.InvariantCulture));
            else if (type == typeof(double) && Number.IsMatch(value) &&
                     double.TryParse(value, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
                values.Add(key, number);
            else throw new FormatException();
        }
        var rules = JsonSerializer.SerializeToElement(values).Deserialize<RoomRules>(Json);
        return new Request("create", Size: size ?? throw new FormatException(), Rules: rules);
    }
}
