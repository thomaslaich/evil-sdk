using System.Text.Json.Nodes;
using Amazon.DynamoDBv2;
using Com.Amazonaws.Dynamodb;
using Aws = Amazon.DynamoDBv2.Model;
using Ns = Com.Amazonaws.Dynamodb;

namespace Bench;

/// <summary>
/// One benchmarked call, written once per SDK.
/// </summary>
/// <remarks>
/// Each <c>Prepare</c> builds the request object up front, outside any timed region, and returns
/// the call. The call returns the SDK's output, or the modeled exception it caught, so the
/// benchmark consumes a result the JIT cannot elide, and parity can map it field by field. The
/// parity gate calls each prepared call twice, so reusing a request object is known to be safe.
/// </remarks>
public sealed record Scenario(
    string Name,
    string Description,
    Func<IAmazonDynamoDB, Func<Task<object>>> PrepareAws,
    Func<IDynamoDB20120810Client, Func<Task<object>>> PrepareNSmithy,
    bool ExpectsModeledError = false
)
{
    public override string ToString() => Name;
}

public static class Scenarios
{
    public static readonly IReadOnlyList<Scenario> All =
    [
        GetItem("get-item-hit", "GetItem of one ~400-byte item", Data.Table, Data.GetPartition, Data.GetHitSk),
        GetItem("get-item-miss", "GetItem of an absent key (empty response)", Data.Table, Data.GetPartition, Data.GetMissSk),
        PutItem(),
        Query("query-1", "q1"),
        Query("query-100", "q100"),
        Query("query-1000", "q1000"),
        BatchGetItem(),
        new Scenario(
            "error-not-found",
            "GetItem on a missing table: modeled ResourceNotFoundException (HTTP 400)",
            aws =>
            {
                var request = new Aws.GetItemRequest
                {
                    TableName = Data.MissingTable,
                    Key = AttributeValues.ToAwsMap(Data.Key(Data.GetPartition, Data.GetHitSk)),
                };
                return async () =>
                {
                    try
                    {
                        return await aws.GetItemAsync(request).ConfigureAwait(false);
                    }
                    catch (Aws.ResourceNotFoundException e)
                    {
                        return e;
                    }
                };
            },
            ns =>
            {
                var input = new GetItemInput(
                    TableName: Data.MissingTable,
                    Key: AttributeValues.ToNsMap(Data.Key(Data.GetPartition, Data.GetHitSk))
                );
                return async () =>
                {
                    try
                    {
                        return await ns.GetItemAsync(input).ConfigureAwait(false);
                    }
                    catch (Ns.ResourceNotFoundException e)
                    {
                        return e;
                    }
                };
            },
            ExpectsModeledError: true
        ),
    ];

    public static Scenario ByName(string name) =>
        All.FirstOrDefault(s => s.Name == name)
        ?? throw new ArgumentException($"Unknown scenario '{name}'. Known: {string.Join(", ", All.Select(s => s.Name))}");

    private static Scenario GetItem(string name, string description, string table, string pk, int sk) =>
        new(
            name,
            description,
            aws =>
            {
                var request = new Aws.GetItemRequest { TableName = table, Key = AttributeValues.ToAwsMap(Data.Key(pk, sk)) };
                return async () => await aws.GetItemAsync(request).ConfigureAwait(false);
            },
            ns =>
            {
                var input = new GetItemInput(TableName: table, Key: AttributeValues.ToNsMap(Data.Key(pk, sk)));
                return async () => await ns.GetItemAsync(input).ConfigureAwait(false);
            }
        );

    private static Scenario PutItem() =>
        new(
            "put-item",
            "PutItem of one ~400-byte item with every attribute kind",
            aws =>
            {
                var request = new Aws.PutItemRequest
                {
                    TableName = Data.Table,
                    Item = AttributeValues.ToAwsMap(Data.Item(Data.PutPartition, 1)),
                };
                return async () => await aws.PutItemAsync(request).ConfigureAwait(false);
            },
            ns =>
            {
                var input = new PutItemInput(TableName: Data.Table, Item: AttributeValues.ToNsMap(Data.Item(Data.PutPartition, 1)));
                return async () => await ns.PutItemAsync(input).ConfigureAwait(false);
            }
        );

    private static Scenario Query(string name, string pk)
    {
        var count = Data.Partitions.Single(p => p.Pk == pk).Count;
        var values = new JsonObject { [":pk"] = new JsonObject { ["S"] = pk } };
        return new(
            name,
            $"Query returning {count} item(s)",
            aws =>
            {
                var request = new Aws.QueryRequest
                {
                    TableName = Data.Table,
                    KeyConditionExpression = "pk = :pk",
                    ExpressionAttributeValues = AttributeValues.ToAwsMap(values),
                };
                return async () => await aws.QueryAsync(request).ConfigureAwait(false);
            },
            ns =>
            {
                var input = new QueryInput(
                    TableName: Data.Table,
                    KeyConditionExpression: "pk = :pk",
                    ExpressionAttributeValues: AttributeValues.ToNsMap(values)
                );
                return async () => await ns.QueryAsync(input).ConfigureAwait(false);
            }
        );
    }

    private static Scenario BatchGetItem()
    {
        var keys = Enumerable.Range(0, Data.BatchGetKeys).Select(i => Data.Key(Data.GetPartition, i)).ToList();
        return new(
            "batch-get-item",
            $"BatchGetItem of {Data.BatchGetKeys} items from one table",
            aws =>
            {
                var request = new Aws.BatchGetItemRequest
                {
                    RequestItems = new Dictionary<string, Aws.KeysAndAttributes>
                    {
                        [Data.Table] = new() { Keys = keys.Select(AttributeValues.ToAwsMap).ToList() },
                    },
                };
                return async () => await aws.BatchGetItemAsync(request).ConfigureAwait(false);
            },
            ns =>
            {
                var input = new BatchGetItemInput(
                    RequestItems: new Dictionary<string, Ns.KeysAndAttributes>
                    {
                        [Data.Table] = new(Keys: keys.Select(k => (IReadOnlyDictionary<string, Ns.AttributeValue>)AttributeValues.ToNsMap(k)).ToList()),
                    }
                );
                return async () => await ns.BatchGetItemAsync(input).ConfigureAwait(false);
            }
        );
    }
}
