// Records the golden exchanges the parity gate and the benchmarks replay.
//
//   dotnet run --project bench/Bench.Capture -c Release [-- --endpoint URL]
//
// Recreates the `bench` table in LocalStack, seeds it, then runs every scenario once with the
// official AWS SDK (the reference client) and writes what went over the wire to
// bench/golden/<scenario>.json. Review the diff after re-recording.

using System.Text;
using System.Text.Json.Nodes;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Bench;

var endpoint = new Uri(Environment.GetEnvironmentVariable("LOCALSTACK_ENDPOINT") ?? "http://localhost:4566");
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--endpoint")
        endpoint = new Uri(args[++i]);
}

using (var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
{
    try
    {
        (await probe.GetAsync(new Uri(endpoint, "/_localstack/health"))).EnsureSuccessStatusCode();
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        Console.Error.WriteLine($"LocalStack is not answering at {endpoint}; start it with `just localstack`.");
        return 2;
    }
}

using var recorder = new RecordingHandler(new SocketsHttpHandler());
using var client = Clients.CreateAws(recorder, endpoint);

try
{
    await RecreateTableAsync(client);
}
catch (TableNotOwnedException e)
{
    Console.Error.WriteLine(
        $"A table named '{Data.Table}' already exists at {endpoint} ({e.Arn}) without the tag "
            + $"{OwnerTag.Key}={OwnerTag.Value}, so it was not created by this harness. Not touching it: "
            + "use a fresh LocalStack (`just localstack`) or remove that table yourself."
    );
    return 3;
}

await SeedAsync(client);

foreach (var scenario in Scenarios.All)
{
    recorder.Exchanges.Clear();
    var result = await scenario.PrepareAws(client)();
    if (recorder.Exchanges.Count != 1)
        throw new InvalidOperationException($"{scenario.Name}: expected one exchange, saw {recorder.Exchanges.Count}.");

    var (request, response) = recorder.Exchanges[0];
    var golden = new Golden(scenario.Name, request, response);
    Check(scenario.Name, golden, Outputs.FromAws(result));
    golden.Save();
    Console.WriteLine(
        $"{scenario.Name,-16} {request.Target,-36} -> {response.Status} {Encoding.UTF8.GetByteCount(response.Body),8:N0} bytes"
    );
}

Console.WriteLine($"wrote {Golden.Directory}");
return 0;

// The harness only ever deletes a table it created: one carrying this tag. Any other table named
// `bench` (another project's, on a shared or persistent LocalStack) is left alone and the capture
// stops instead.
static async Task RecreateTableAsync(IAmazonDynamoDB client)
{
    TableDescription? existing = null;
    try
    {
        existing = (await client.DescribeTableAsync(Data.Table)).Table;
    }
    catch (ResourceNotFoundException) { }

    if (existing is not null)
    {
        var tags = await client.ListTagsOfResourceAsync(new ListTagsOfResourceRequest { ResourceArn = existing.TableArn });
        if (tags.Tags?.Any(t => t.Key == OwnerTag.Key && t.Value == OwnerTag.Value) != true)
            throw new TableNotOwnedException(existing.TableArn);

        await client.DeleteTableAsync(Data.Table);
        await WaitAsync(async () =>
        {
            try
            {
                await client.DescribeTableAsync(Data.Table);
                return false;
            }
            catch (ResourceNotFoundException)
            {
                return true;
            }
        });
    }

    await client.CreateTableAsync(
        new CreateTableRequest
        {
            TableName = Data.Table,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            AttributeDefinitions =
            [
                new AttributeDefinition(Data.PartitionKey, ScalarAttributeType.S),
                new AttributeDefinition(Data.SortKey, ScalarAttributeType.N),
            ],
            KeySchema = [new KeySchemaElement(Data.PartitionKey, KeyType.HASH), new KeySchemaElement(Data.SortKey, KeyType.RANGE)],
            Tags = [new Tag { Key = OwnerTag.Key, Value = OwnerTag.Value }],
        }
    );
    await WaitAsync(async () => (await client.DescribeTableAsync(Data.Table)).Table.TableStatus == TableStatus.ACTIVE);
}

static async Task SeedAsync(IAmazonDynamoDB client)
{
    var items = Data.Partitions.SelectMany(p => Enumerable.Range(0, p.Count).Select(i => Data.Item(p.Pk, i)));
    foreach (var chunk in items.Chunk(25))
    {
        var pending = new Dictionary<string, List<WriteRequest>>
        {
            [Data.Table] = chunk.Select(item => new WriteRequest(new PutRequest(AttributeValues.ToAwsMap(item)))).ToList(),
        };
        while (pending is { Count: > 0 })
        {
            var response = await client.BatchWriteItemAsync(pending);
            pending = response.UnprocessedItems;
        }
    }
}

static async Task WaitAsync(Func<Task<bool>> done)
{
    for (var attempt = 0; attempt < 60; attempt++)
    {
        if (await done())
            return;
        await Task.Delay(500);
    }

    throw new TimeoutException("LocalStack did not settle the table in 30 s.");
}

// What each capture must look like before it is worth keeping: the same expectations the parity
// gate applies on replay, plus the reference SDK's own parse agreeing with the wire.
static void Check(string scenario, Golden golden, JsonObject parsed)
{
    var failures = Expectations.Check(scenario, golden);
    if (failures.Count > 0)
        throw new InvalidOperationException($"{scenario}: unexpected response:\n  " + string.Join("\n  ", failures));

    var diffs = JsonDiff.Compare(Outputs.FromWire(golden.Response), parsed, "result");
    if (diffs.Count > 0)
        throw new InvalidOperationException($"{scenario}: the AWS SDK's parse differs from the wire:\n  " + string.Join("\n  ", diffs));
}

static class OwnerTag
{
    public const string Key = "evil-sdk:owner";
    public const string Value = "bench-capture";
}

sealed class TableNotOwnedException(string arn) : Exception($"{arn} is not owned by bench-capture")
{
    public string Arn { get; } = arn;
}

/// <summary>Passes requests to LocalStack and keeps a copy of each exchange.</summary>
sealed class RecordingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    public List<(WireRequest Request, GoldenResponse Response)> Exchanges { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var response = await base.SendAsync(request, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);

        var headers = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in GoldenResponse.KeptHeaders)
        {
            if (response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values))
                headers[name] = string.Join(", ", values);
        }

        Exchanges.Add((WireRequest.From(request, body), new GoldenResponse((int)response.StatusCode, headers, Encoding.UTF8.GetString(bytes))));

        // Hand the SDK an unread copy, with the original content headers.
        var copy = new ByteArrayContent(bytes);
        foreach (var header in response.Content.Headers)
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        response.Content = copy;
        return response;
    }
}
