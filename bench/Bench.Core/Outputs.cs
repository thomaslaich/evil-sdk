using System.Text.Json.Nodes;
using Amazon.DynamoDBv2;
using Aws = Amazon.DynamoDBv2.Model;
using Ns = Com.Amazonaws.Dynamodb;

namespace Bench;

/// <summary>
/// Turns what a client returned (an output, or the modeled exception it threw) into DynamoDB's
/// wire JSON, field by field, so both SDKs' parsed results can be compared with each other and
/// with the captured response body.
/// </summary>
/// <remarks>
/// Every member of the outputs the scenarios use is mapped. A member a mapper does not know is
/// emitted as <c>"&lt;unmapped&gt;"</c> rather than dropped, so it shows up as a difference.
/// </remarks>
public static class Outputs
{
    public static JsonObject FromWire(GoldenResponse response)
    {
        var body = response.ParsedBody?.AsObject() ?? new JsonObject();
        if (response.Status < 300)
            return body;

        var type = body["__type"]?.GetValue<string>() ?? "";
        var message = (body["message"] ?? body["Message"])?.GetValue<string>();
        return Error(type[(type.LastIndexOf('#') + 1)..], message);
    }

    public static JsonObject FromAws(object result) =>
        result switch
        {
            Aws.GetItemResponse r => Obj(
                ("Item", AttributeValues.FromAwsMap(r.Item)),
                ("ConsumedCapacity", Capacity(r.ConsumedCapacity))
            ),
            Aws.PutItemResponse r => Obj(
                ("Attributes", AttributeValues.FromAwsMap(r.Attributes)),
                ("ConsumedCapacity", Capacity(r.ConsumedCapacity)),
                ("ItemCollectionMetrics", r.ItemCollectionMetrics is null ? null : "<unmapped>")
            ),
            Aws.QueryResponse r => Obj(
                ("ConsumedCapacity", Capacity(r.ConsumedCapacity)),
                ("Count", r.Count),
                ("Items", r.Items is null ? null : new JsonArray(r.Items.Select(i => (JsonNode?)AttributeValues.FromAwsMap(i)).ToArray())),
                ("LastEvaluatedKey", AttributeValues.FromAwsMap(r.LastEvaluatedKey)),
                ("ScannedCount", r.ScannedCount)
            ),
            Aws.BatchGetItemResponse r => Obj(
                ("ConsumedCapacity", r.ConsumedCapacity is null ? null : new JsonArray(r.ConsumedCapacity.Select(c => (JsonNode?)Capacity(c)).ToArray())),
                ("Responses", r.Responses is null ? null : MapOf(r.Responses, items => new JsonArray(items.Select(i => (JsonNode?)AttributeValues.FromAwsMap(i)).ToArray()))),
                ("UnprocessedKeys", r.UnprocessedKeys is null ? null : MapOf(r.UnprocessedKeys, k => Obj(
                    ("Keys", k.Keys is null ? null : new JsonArray(k.Keys.Select(x => (JsonNode?)AttributeValues.FromAwsMap(x)).ToArray())),
                    ("ProjectionExpression", k.ProjectionExpression),
                    ("ConsistentRead", k.ConsistentRead)
                )))
            ),
            AmazonDynamoDBException e => Error(e.ErrorCode, e.Message),
            _ => throw new NotSupportedException($"No mapper for {result.GetType()}"),
        };

    public static JsonObject FromNs(object result) =>
        result switch
        {
            Ns.GetItemOutput r => Obj(
                ("Item", AttributeValues.FromNsMap(r.Item)),
                ("ConsumedCapacity", Capacity(r.ConsumedCapacity))
            ),
            Ns.PutItemOutput r => Obj(
                ("Attributes", AttributeValues.FromNsMap(r.Attributes)),
                ("ConsumedCapacity", Capacity(r.ConsumedCapacity)),
                ("ItemCollectionMetrics", r.ItemCollectionMetrics is null ? null : "<unmapped>")
            ),
            Ns.QueryOutput r => Obj(
                ("ConsumedCapacity", Capacity(r.ConsumedCapacity)),
                ("Count", r.Count),
                ("Items", r.Items is null ? null : new JsonArray(r.Items.Select(i => (JsonNode?)AttributeValues.FromNsMap(i)).ToArray())),
                ("LastEvaluatedKey", AttributeValues.FromNsMap(r.LastEvaluatedKey)),
                ("ScannedCount", r.ScannedCount)
            ),
            Ns.BatchGetItemOutput r => Obj(
                ("ConsumedCapacity", r.ConsumedCapacity is null ? null : new JsonArray(r.ConsumedCapacity.Select(c => (JsonNode?)Capacity(c)).ToArray())),
                ("Responses", r.Responses is null ? null : MapOf(r.Responses, items => new JsonArray(items.Select(i => (JsonNode?)AttributeValues.FromNsMap(i)).ToArray()))),
                ("UnprocessedKeys", r.UnprocessedKeys is null ? null : MapOf(r.UnprocessedKeys, k => Obj(
                    ("Keys", new JsonArray(k.Keys.Select(x => (JsonNode?)AttributeValues.FromNsMap(x)).ToArray())),
                    ("ProjectionExpression", k.ProjectionExpression),
                    ("ConsistentRead", k.ConsistentRead)
                )))
            ),
            Exception e when e.GetType().Namespace == typeof(Ns.ResourceNotFoundException).Namespace =>
                Error(e.GetType().Name, e.Message),
            NSmithy.Client.SmithyClientException e => Error(e.ErrorCode ?? e.GetType().Name, e.Message),
            _ => throw new NotSupportedException($"No mapper for {result.GetType()}"),
        };

    private static JsonObject Error(string type, string? message) => Obj(("__type", type), ("message", message));

    private static JsonObject? Capacity(Aws.ConsumedCapacity? c) =>
        c is null
            ? null
            : Obj(
                ("TableName", c.TableName),
                ("CapacityUnits", c.CapacityUnits),
                ("ReadCapacityUnits", c.ReadCapacityUnits),
                ("WriteCapacityUnits", c.WriteCapacityUnits),
                ("Table", c.Table is null ? null : "<unmapped>")
            );

    private static JsonObject? Capacity(Ns.ConsumedCapacity? c) =>
        c is null
            ? null
            : Obj(
                ("TableName", c.TableName),
                ("CapacityUnits", c.CapacityUnits),
                ("ReadCapacityUnits", c.ReadCapacityUnits),
                ("WriteCapacityUnits", c.WriteCapacityUnits),
                ("Table", c.Table is null ? null : "<unmapped>")
            );

    private static JsonObject MapOf<T>(IEnumerable<KeyValuePair<string, T>> map, Func<T, JsonNode?> value)
    {
        var result = new JsonObject();
        foreach (var (name, v) in map)
            result[name] = value(v);
        return result;
    }

    /// <summary>An object of the given members, leaving out the absent (null) ones.</summary>
    private static JsonObject Obj(params (string Name, object? Value)[] members)
    {
        var result = new JsonObject();
        foreach (var (name, value) in members)
        {
            if (value is null)
                continue;
            result[name] = value switch
            {
                JsonNode node => node,
                string s => s,
                int i => i,
                double d => d,
                bool b => b,
                _ => throw new NotSupportedException(value.GetType().Name),
            };
        }

        return result;
    }
}
