using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace Bench.Parity;

/// <summary>
/// The gate must reject captures that are valid exchanges but the wrong workload for the
/// scenario's name, so a swapped or hand-edited golden file cannot be benchmarked as something else.
/// </summary>
public sealed class GateNegativeTests
{
    private static Golden Substitute(string scenario, string responseFrom) =>
        Golden.Load(scenario) with { Response = Golden.Load(responseFrom).Response };

    private static async Task AssertFailsAsync(string scenario, Golden golden, string expectedFailure)
    {
        var result = await ParityGate.CheckAsync(Scenarios.ByName(scenario), golden);
        Assert.False(result.Passed, $"{scenario} passed parity with a substituted capture");
        Assert.Contains(result.Failures, f => f.Contains(expectedFailure, StringComparison.Ordinal));
    }

    [Fact]
    public Task Query1000WithQuery1ResponseFails() =>
        AssertFailsAsync("query-1000", Substitute("query-1000", "query-1"), "expected 1000 Items, got 1");

    [Fact]
    public Task Query100WithQuery1000ResponseFails() =>
        AssertFailsAsync("query-100", Substitute("query-100", "query-1000"), "expected 100 Items, got 1000");

    [Fact]
    public Task ErrorScenarioWithASuccessfulResponseFails() =>
        AssertFailsAsync("error-not-found", Substitute("error-not-found", "get-item-miss"), "status 200, expected 400");

    [Fact]
    public Task GetItemHitWithMissResponseFails() =>
        AssertFailsAsync("get-item-hit", Substitute("get-item-hit", "get-item-miss"), "no Item");

    [Fact]
    public Task GetItemMissWithHitResponseFails() =>
        AssertFailsAsync("get-item-miss", Substitute("get-item-miss", "get-item-hit"), "expected an empty object");

    [Fact]
    public Task GoldenFileForAnotherScenarioFails() =>
        AssertFailsAsync("query-100", Golden.Load("query-1"), "golden file is for 'query-1'");

    /// <summary>Count alone is not trusted: the Items actually present must match it.</summary>
    [Fact]
    public async Task QueryWhoseItemsDisagreeWithCountFails()
    {
        var golden = Golden.Load("query-100");
        var body = golden.Response.ParsedBody!.AsObject();
        body["Items"]!.AsArray().RemoveAt(99);
        var edited = golden with { Response = golden.Response with { Body = body.ToJsonString() } };

        await AssertFailsAsync("query-100", edited, "expected 100 Items, got 99");
    }

    /// <summary>The error path must surface the modeled exception, not just any error-shaped result.</summary>
    [Fact]
    public async Task ErrorScenarioWithAnotherModeledErrorFails()
    {
        var golden = Golden.Load("error-not-found");
        var body = new JsonObject { ["__type"] = "ResourceNotFoundException", ["message"] = "x" };
        // A 400 that names the right type passes the capture checks; a 500 does not, and neither
        // SDK would map it to ResourceNotFoundException.
        var edited = golden with { Response = golden.Response with { Status = 500, Body = body.ToJsonString() } };

        await AssertFailsAsync("error-not-found", edited, "status 500, expected 400");
    }
}

/// <summary>Retries are off on both sides for transport failures too, not only for HTTP errors.</summary>
public sealed class TransportFailureTests
{
    private sealed class ResettingHandler : HttpMessageHandler
    {
        public int Sends;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Sends);
            throw new HttpRequestException(
                "connection reset",
                new IOException("reset", new SocketException((int)SocketError.ConnectionReset))
            );
        }
    }

    [Fact]
    public async Task AwsSdkSendsOnceOnConnectionReset()
    {
        using var handler = new ResettingHandler();
        using var aws = Clients.CreateAws(handler);
        await Assert.ThrowsAnyAsync<Exception>(Scenarios.ByName("get-item-hit").PrepareAws(aws));
        Assert.Equal(1, handler.Sends);
    }

    [Fact]
    public async Task NSmithySendsOnceOnConnectionReset()
    {
        using var handler = new ResettingHandler();
        using var ns = Clients.CreateNSmithy(handler);
        await Assert.ThrowsAnyAsync<Exception>(Scenarios.ByName("get-item-hit").PrepareNSmithy(ns.Client));
        Assert.Equal(1, handler.Sends);
    }
}
