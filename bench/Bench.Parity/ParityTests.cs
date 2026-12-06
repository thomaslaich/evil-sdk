using Amazon.Runtime;
using Amazon.DynamoDBv2.Model;
using NSmithy.Aws;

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
    /// The replay sends the captured x-amz-crc32, so both SDKs validate it in the timed path. This
    /// proves each check is real: with a wrong checksum replayed, the call fails. The parity gate
    /// covers the captured, correct checksum for every scenario.
    /// </summary>
    [Fact]
    public async Task BothSdksRejectAWrongCrc32()
    {
        var golden = Golden.Load("get-item-hit");
        var headers = new SortedDictionary<string, string>(golden.Response.Headers) { ["x-amz-crc32"] = "1" };
        var tampered = golden.Response with { Headers = headers };
        var scenario = Scenarios.ByName("get-item-hit");

        using (var transport = new ReplayTransport(tampered))
        using (var aws = Clients.CreateAws(transport))
        {
            var error = await Assert.ThrowsAnyAsync<Exception>(scenario.PrepareAws(aws));
            Assert.Contains("CRC", error.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        using (var transport = new ReplayTransport(tampered))
        using (var ns = Clients.CreateNSmithy(transport))
        {
            await Assert.ThrowsAsync<AwsChecksumMismatchException>(scenario.PrepareNSmithy(ns.Client));
        }
    }

    /// <summary>And with the captured, correct checksum replayed, both calls succeed.</summary>
    [Fact]
    public async Task BothSdksAcceptTheCapturedCrc32()
    {
        var golden = Golden.Load("get-item-hit");
        Assert.True(golden.Response.Headers.ContainsKey("x-amz-crc32"), "the capture has no x-amz-crc32");
        var scenario = Scenarios.ByName("get-item-hit");

        using (var transport = new ReplayTransport(golden.Response))
        using (var aws = Clients.CreateAws(transport))
            Assert.NotNull(((GetItemResponse)await scenario.PrepareAws(aws)()).Item);

        using (var transport = new ReplayTransport(golden.Response))
        using (var ns = Clients.CreateNSmithy(transport))
            Assert.NotNull(await scenario.PrepareNSmithy(ns.Client)());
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
