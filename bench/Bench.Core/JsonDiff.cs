using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bench;

/// <summary>
/// Structural JSON comparison: object members in any order, arrays in order, numbers by value.
/// </summary>
public static class JsonDiff
{
    private const int MaxDiffs = 20;

    public static IReadOnlyList<string> Compare(JsonNode? expected, JsonNode? actual, string path = "$")
    {
        var diffs = new List<string>();
        Walk(expected, actual, path, diffs);
        return diffs;
    }

    private static void Walk(JsonNode? expected, JsonNode? actual, string path, List<string> diffs)
    {
        if (diffs.Count >= MaxDiffs)
            return;

        switch (expected, actual)
        {
            case (null, null):
                return;
            case (null, _):
                diffs.Add($"{path}: expected absent, got {Short(actual)}");
                return;
            case (_, null):
                diffs.Add($"{path}: expected {Short(expected)}, got absent");
                return;
            case (JsonObject e, JsonObject a):
                foreach (var (name, value) in e)
                {
                    if (!a.TryGetPropertyValue(name, out var other))
                        diffs.Add($"{path}.{name}: expected {Short(value)}, got absent");
                    else
                        Walk(value, other, $"{path}.{name}", diffs);
                }

                foreach (var (name, value) in a)
                {
                    if (!e.ContainsKey(name))
                        diffs.Add($"{path}.{name}: expected absent, got {Short(value)}");
                }

                return;
            case (JsonArray e, JsonArray a):
                if (e.Count != a.Count)
                {
                    diffs.Add($"{path}: expected {e.Count} elements, got {a.Count}");
                    return;
                }

                for (var i = 0; i < e.Count; i++)
                    Walk(e[i], a[i], $"{path}[{i}]", diffs);
                return;
            case (JsonValue e, JsonValue a):
                if (!ValuesEqual(e, a))
                    diffs.Add($"{path}: expected {Short(e)}, got {Short(a)}");
                return;
            default:
                diffs.Add($"{path}: expected {Short(expected)}, got {Short(actual)}");
                return;
        }
    }

    private static bool ValuesEqual(JsonValue expected, JsonValue actual)
    {
        var e = expected.GetValueKind();
        var a = actual.GetValueKind();
        if (e != a)
            return false;

        return e switch
        {
            JsonValueKind.Number => decimal.Parse(expected.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)
                == decimal.Parse(actual.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture),
            JsonValueKind.String => expected.GetValue<string>() == actual.GetValue<string>(),
            _ => expected.ToJsonString() == actual.ToJsonString(),
        };
    }

    private static string Short(JsonNode? node)
    {
        var text = node?.ToJsonString() ?? "null";
        return text.Length > 120 ? text[..120] + "…" : text;
    }
}
