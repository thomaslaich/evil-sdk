using Amazon.DynamoDBv2;
using BenchmarkDotNet.Attributes;

namespace Bench.Micro;

/// <summary>
/// One client call per invocation: marshal and sign the request, hand it to the replay
/// transport, unmarshal the captured response.
/// </summary>
/// <remarks>
/// The request object is built once in setup (see <see cref="Scenario"/>); the response object is
/// new each call. The transport replays bytes recorded from LocalStack, so no socket is involved.
/// </remarks>
[MemoryDiagnoser]
public class ClientBenchmarks
{
    private ReplayTransport transport = null!;
    private AmazonDynamoDBClient? aws;
    private NSmithyClient? nsmithy;
    private Func<Task<object>> call = null!;

    [ParamsSource(nameof(ScenarioNames))]
    public string Scenario { get; set; } = "";

    [ParamsSource(nameof(SdkNames))]
    public string Sdk { get; set; } = Clients.AwsSdk;

    public static IEnumerable<string> ScenarioNames => Scenarios.All.Select(s => s.Name);

    public static IEnumerable<string> SdkNames => Clients.Names;

    [GlobalSetup]
    public async Task SetupAsync()
    {
        var scenario = Scenarios.ByName(Scenario);
        transport = new ReplayTransport(Golden.Load(Scenario).Response);
        if (Sdk == Clients.AwsSdk)
        {
            aws = Clients.CreateAws(transport);
            call = scenario.PrepareAws(aws);
        }
        else
        {
            nsmithy = Clients.CreateNSmithy(transport);
            call = scenario.PrepareNSmithy(nsmithy.Client);
        }

        // One untimed call, so a broken path fails setup instead of being measured.
        _ = await call();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        aws?.Dispose();
        nsmithy?.Dispose();
        transport.Dispose();
    }

    [Benchmark]
    public Task<object> Call() => call();
}
