namespace Bench;

/// <summary>
/// The fairness gate: for a scenario, both SDKs must send the captured request and parse the
/// captured response into the same values. Benchmarks refuse to run unless every scenario passes.
/// </summary>
public static class ParityGate
{
    /// <summary>Each prepared call runs this many times, to prove reusing the request object is safe.</summary>
    private const int Calls = 2;

    public sealed record Result(string Scenario, IReadOnlyList<string> Failures)
    {
        public bool Passed => Failures.Count == 0;
    }

    public static async Task<IReadOnlyList<Result>> CheckAllAsync()
    {
        var results = new List<Result>();
        foreach (var scenario in Scenarios.All)
            results.Add(await CheckAsync(scenario));
        return results;
    }

    public static async Task<Result> CheckAsync(Scenario scenario)
    {
        var golden = Golden.Load(scenario.Name);
        var expected = Outputs.FromWire(golden.Response);
        var failures = new List<string>();

        using var awsTransport = new ReplayTransport(golden.Response, record: true);
        using (var aws = Clients.CreateAws(awsTransport))
        {
            var call = scenario.PrepareAws(aws);
            for (var i = 1; i <= Calls; i++)
                Compare($"{Clients.AwsSdk} call {i}", Outputs.FromAws(await call()));
        }

        using var nsTransport = new ReplayTransport(golden.Response, record: true);
        using (var ns = Clients.CreateNSmithy(nsTransport))
        {
            var call = scenario.PrepareNSmithy(ns.Client);
            for (var i = 1; i <= Calls; i++)
                Compare($"{Clients.NSmithy} call {i}", Outputs.FromNs(await call()));
        }

        CheckRequests(Clients.AwsSdk, awsTransport.Captures);
        CheckRequests(Clients.NSmithy, nsTransport.Captures);

        var awsHost = awsTransport.Captures.FirstOrDefault()?.Host;
        var nsHost = nsTransport.Captures.FirstOrDefault()?.Host;
        if (awsHost != nsHost)
            failures.Add($"endpoint host: {Clients.AwsSdk} sent to '{awsHost}', {Clients.NSmithy} to '{nsHost}'");

        return new Result(scenario.Name, failures);

        void Compare(string who, System.Text.Json.Nodes.JsonObject actual)
        {
            foreach (var diff in JsonDiff.Compare(expected, actual, "result"))
                failures.Add($"{who}: {diff}");
        }

        void CheckRequests(string who, IReadOnlyList<WireRequest> captures)
        {
            // One request per call: anything more would mean a retry or a hidden extra call.
            if (captures.Count != Calls)
                failures.Add($"{who}: expected {Calls} requests on the wire, saw {captures.Count}");

            for (var i = 0; i < captures.Count; i++)
            {
                if (captures[i].AuthScheme != "AWS4-HMAC-SHA256")
                    failures.Add($"{who} request {i + 1}: expected a SigV4 signature, got '{captures[i].AuthScheme}'");
                foreach (var diff in captures[i].DiffFrom(golden.Request))
                    failures.Add($"{who} request {i + 1}: {diff}");
            }
        }
    }
}
