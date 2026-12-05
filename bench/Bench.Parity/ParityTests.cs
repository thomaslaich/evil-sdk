using Amazon.Runtime;
using Amazon.DynamoDBv2.Model;

namespace Bench.Parity;

public sealed class ParityTests
{
    public static TheoryData<string> ScenarioNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var scenario in Scenarios.All)
                data.Add(scenario.Name);
            return data;
        }
    }

    /// <summary>
    /// Both SDKs send the captured request (method, path, query, X-Amz-Target, Content-Type media
    /// type, body as JSON, and the same endpoint host) once per call, and parse the captured
    /// response into the same values, field by field.
    /// </summary>
    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public async Task BothSdksSendAndParseTheSame(string scenario)
    {
        var result = await ParityGate.CheckAsync(Scenarios.ByName(scenario));
        Assert.True(result.Passed, $"{scenario}:\n  " + string.Join("\n  ", result.Failures));
    }

    [Fact]
    public void EveryScenarioHasAGoldenCapture()
    {
        foreach (var scenario in Scenarios.All)
            Assert.True(File.Exists(Golden.PathFor(scenario.Name)), $"missing {Golden.PathFor(scenario.Name)}");
    }

    /// <summary>
    /// The replay leaves out x-amz-crc32 because the AWS SDK checks it whenever it is present.
    /// This proves the check is real: with a wrong checksum replayed, the call fails.
    /// </summary>
    [Fact]
    public async Task AwsSdkValidatesCrc32WhenTheHeaderIsReplayed()
    {
        var golden = Golden.Load("get-item-hit");
        var headers = new SortedDictionary<string, string>(golden.Response.Headers) { ["x-amz-crc32"] = "1" };
        using var transport = new ReplayTransport(golden.Response with { Headers = headers }, replayCrc32: true);
        using var client = Clients.CreateAws(transport);

        var call = Scenarios.ByName("get-item-hit").PrepareAws(client);
        var error = await Assert.ThrowsAnyAsync<Exception>(call);
        Assert.Contains("CRC", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>And with the captured, correct checksum replayed, the call succeeds.</summary>
    [Fact]
    public async Task AwsSdkAcceptsTheCapturedCrc32()
    {
        var golden = Golden.Load("get-item-hit");
        using var transport = new ReplayTransport(golden.Response, replayCrc32: true);
        using var client = Clients.CreateAws(transport);

        var result = await Scenarios.ByName("get-item-hit").PrepareAws(client)();
        Assert.NotNull(((GetItemResponse)result).Item);
    }

    /// <summary>Retries are off on both sides: a 500 is surfaced after one request.</summary>
    [Fact]
    public async Task NeitherSdkRetries()
    {
        var failure = new GoldenResponse(
            500,
            new SortedDictionary<string, string> { ["Content-Type"] = "application/x-amz-json-1.0" },
            "{\"__type\":\"com.amazonaws.dynamodb.v20120810#InternalServerError\",\"message\":\"boom\"}"
        );
        var scenario = Scenarios.ByName("get-item-hit");

        using (var transport = new ReplayTransport(failure, record: true))
        using (var aws = Clients.CreateAws(transport))
        {
            await Assert.ThrowsAnyAsync<AmazonServiceException>(scenario.PrepareAws(aws));
            Assert.Single(transport.Captures);
        }

        using (var transport = new ReplayTransport(failure, record: true))
        using (var ns = Clients.CreateNSmithy(transport))
        {
            await Assert.ThrowsAnyAsync<Exception>(scenario.PrepareNSmithy(ns.Client));
            Assert.Single(transport.Captures);
        }
    }
}
