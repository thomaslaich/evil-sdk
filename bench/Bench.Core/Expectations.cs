using System.Globalization;
using System.Text.Json.Nodes;

namespace Bench;

/// <summary>
/// What each scenario's captured response must contain for the scenario's name to be true:
/// a query named query-1000 returns 1000 items in one page, the error scenario is an HTTP 400
/// ResourceNotFoundException, and so on.
/// </summary>
/// <remarks>
/// The capture checks this before saving a golden file, and the parity gate checks it again before
/// replaying one, so a swapped or hand-edited file cannot be benchmarked under the wrong name.
/// </remarks>
public static class Expectations
{
    /// <summary>The ways <paramref name="golden"/> fails to be a capture of <paramref name="scenario"/>; empty when it is one.</summary>
    public static IReadOnlyList<string> Check(string scenario, Golden golden)
    {
        var failures = new List<string>();
        if (golden.Scenario != scenario)
            failures.Add($"golden file is for '{golden.Scenario}', not '{scenario}'");

        var response = golden.Response;
        JsonObject? body;
        try
        {
            body = response.ParsedBody as JsonObject;
        }
        catch (System.Text.Json.JsonException e)
        {
            failures.Add($"response body is not JSON: {e.Message}");
            return failures;
        }

        if (scenario == "error-not-found")
        {
            Require(response.Status == 400, $"status {response.Status}, expected 400");
            var type = body?["__type"]?.GetValue<string>() ?? "";
            Require(
                type[(type.LastIndexOf('#') + 1)..] == "ResourceNotFoundException",
                $"__type '{type}', expected ResourceNotFoundException"
            );
            return failures;
        }

        Require(response.Status == 200, $"status {response.Status}, expected 200");
        if (body is null)
        {
            failures.Add("response body is not a JSON object");
            return failures;
        }

        switch (scenario)
        {
            case "get-item-hit":
                var item = body["Item"] as JsonObject;
                Require(item is not null, "no Item");
                Require(
                    item?[Data.PartitionKey]?["S"]?.GetValue<string>() == Data.GetPartition
                        && item?[Data.SortKey]?["N"]?.GetValue<string>() == Data.GetHitSk.ToString(CultureInfo.InvariantCulture),
                    $"Item is not {Data.GetPartition}/{Data.GetHitSk}"
                );
                break;
            case "get-item-miss":
            case "put-item":
                Require(body.Count == 0, $"expected an empty object, got {Short(body)}");
                break;
            case "batch-get-item":
                var responses = body["Responses"]?[Data.Table] as JsonArray;
                Require(responses?.Count == Data.BatchGetKeys, $"expected {Data.BatchGetKeys} items, got {responses?.Count}");
                Require(
                    body["UnprocessedKeys"] is null or JsonObject { Count: 0 },
                    "UnprocessedKeys is not empty"
                );
                break;
            case var q when q.StartsWith("query-", StringComparison.Ordinal):
                var expected = int.Parse(q["query-".Length..], CultureInfo.InvariantCulture);
                var items = body["Items"] as JsonArray;
                Require(items?.Count == expected, $"expected {expected} Items, got {items?.Count}");
                Require(body["Count"]?.GetValue<int>() == expected, $"expected Count {expected}, got {body["Count"]}");
                Require(body["LastEvaluatedKey"] is null, "response is paged (LastEvaluatedKey is set)");
                break;
            default:
                failures.Add($"no expectations defined for '{scenario}'");
                break;
        }

        return failures;

        void Require(bool condition, string failure)
        {
            if (!condition)
                failures.Add(failure);
        }
    }

    private static string Short(JsonNode node)
    {
        var text = node.ToJsonString();
        return text.Length > 120 ? text[..120] + "…" : text;
    }
}
