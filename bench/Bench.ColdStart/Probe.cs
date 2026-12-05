using System.Diagnostics;
using System.Globalization;

namespace Bench.ColdStart;

/// <summary>
/// The body of both cold-start probes, linked into each.
/// </summary>
/// <remarks>
/// <c>probe &lt;response-body-file&gt; [--noop]</c>. Reads the captured GetItem response, then times
/// constructing the client and its first call, and prints both on one line for the runner. With
/// <c>--noop</c> it exits after reading the file without touching the SDK, which measures the
/// process and runtime start-up floor for the same app.
/// </remarks>
public static class Probe
{
    public static async Task<int> RunAsync(
        string[] args,
        Func<HttpMessageHandler, (IDisposable Client, Func<Task<object>> Call)> create
    )
    {
        var body = await File.ReadAllTextAsync(args[0]);
        if (args.Contains("--noop"))
        {
            Console.WriteLine("construct_us=0 first_call_us=0");
            return 0;
        }

        var response = new GoldenResponse(
            200,
            new SortedDictionary<string, string> { ["Content-Type"] = "application/x-amz-json-1.0" },
            body
        );

        var watch = Stopwatch.StartNew();
        using var transport = new ReplayTransport(response);
        var (client, call) = create(transport);
        var constructed = watch.Elapsed;
        var result = await call();
        var called = watch.Elapsed;
        client.Dispose();

        if (result is null)
            return 1;

        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"construct_us={constructed.TotalMicroseconds:0} first_call_us={(called - constructed).TotalMicroseconds:0}"
            )
        );
        return 0;
    }
}
