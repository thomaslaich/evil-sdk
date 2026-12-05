// Per-call benchmarks for the AWS SDK and the NSmithy DynamoDB client.
//
//   dotnet run -c Release --project bench/Bench.Micro -- --filter '*' --inProcess --artifacts bench/results/micro
//
// Refuses to run unless the runtime knobs took effect and every scenario passes the parity gate.
// After the run, writes ratios.md (both SDKs side by side per scenario) next to the reports.

using System.Globalization;
using System.Runtime;
using System.Text;
using Bench;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

if (GCSettings.IsServerGC || GCSettings.LatencyMode == GCLatencyMode.Interactive)
{
    Console.Error.WriteLine("Expected workstation non-concurrent GC; check Bench.Micro.csproj.");
    return 3;
}

if (AppContext.GetData("System.Runtime.TieredPGO") is not (false or "false"))
{
    Console.Error.WriteLine("Expected TieredPGO off; check Bench.Micro.csproj.");
    return 3;
}

var failed = (await ParityGate.CheckAllAsync()).Where(r => !r.Passed).ToList();
if (failed.Count > 0)
{
    Console.Error.WriteLine("Parity failed; not benchmarking.");
    foreach (var result in failed)
        Console.Error.WriteLine($"  {result.Scenario}:\n    " + string.Join("\n    ", result.Failures));
    return 1;
}

Console.WriteLine($"Parity passed for {Scenarios.All.Count} scenarios.");

var summaries = BenchmarkSwitcher.FromAssembly(typeof(Bench.Micro.ClientBenchmarks).Assembly).Run(args).ToList();

var artifacts = "BenchmarkDotNet.Artifacts";
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--artifacts")
        artifacts = args[i + 1];
}

var client = summaries.FirstOrDefault(s => s.BenchmarksCases.Any(b => b.Descriptor.Type == typeof(Bench.Micro.ClientBenchmarks)));
if (client is not null)
{
    Directory.CreateDirectory(artifacts);
    var path = Path.Combine(artifacts, "ratios.md");
    File.WriteAllText(path, Ratios.Render(client));
    Console.WriteLine($"wrote {path}");
}

// A run that measured nothing (a filter that matched no benchmark) must not look like success, or
// automation would take the previous report for this run's. Listing and help are not runs.
string[] informational = ["--list", "--help", "-h", "-?", "--version", "--info"];
if (!args.Any(a => informational.Contains(a, StringComparer.OrdinalIgnoreCase)) && summaries.Sum(s => s.Reports.Length) == 0)
{
    Console.Error.WriteLine("No benchmark ran (does the filter match anything?); no report was written.");
    return 4;
}

return summaries.Any(s => s.HasCriticalValidationErrors || s.Reports.Any(r => !r.Success)) ? 1 : 0;

internal static class Ratios
{
    public static string Render(Summary summary)
    {
        var rows = summary
            .Reports.Where(r => r.Success && r.ResultStatistics is not null)
            .Select(r => new
            {
                Scenario = (string)r.BenchmarkCase.Parameters["Scenario"],
                Sdk = (string)r.BenchmarkCase.Parameters["Sdk"],
                Median = r.ResultStatistics!.Median,
                Mean = r.ResultStatistics.Mean,
                Error = r.ResultStatistics.StandardError,
                Allocated = r.GcStats.GetBytesAllocatedPerOperation(r.BenchmarkCase) ?? 0,
            })
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("# AWS SDK vs NSmithy, DynamoDB client, per call");
        sb.AppendLine();
        sb.AppendLine("Ratios are AWS SDK / NSmithy: above 1 means NSmithy is faster or allocates less.");
        sb.AppendLine("Times are medians; the full statistics are in the BenchmarkDotNet report next to this file.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | AWS SDK | NSmithy | Time ratio | AWS SDK alloc | NSmithy alloc | Alloc ratio |");
        sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var scenario in Scenarios.All.Select(s => s.Name))
        {
            var aws = rows.FirstOrDefault(r => r.Scenario == scenario && r.Sdk == Clients.AwsSdk);
            var ns = rows.FirstOrDefault(r => r.Scenario == scenario && r.Sdk == Clients.NSmithy);
            if (aws is null || ns is null)
                continue;
            sb.AppendLine(
                $"| {scenario} | {Time(aws.Median)} | {Time(ns.Median)} | {aws.Median / ns.Median:0.00}x "
                    + $"| {Bytes(aws.Allocated)} | {Bytes(ns.Allocated)} | {(double)aws.Allocated / Math.Max(1, ns.Allocated):0.00}x |"
            );
        }

        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var line in summary.HostEnvironmentInfo.ToFormattedString())
            sb.AppendLine(line);
        sb.AppendLine(summary.AllRuntimes);
        sb.AppendLine("```");
        return sb.ToString();
    }

    private static string Time(double ns) =>
        ns >= 1_000_000 ? $"{ns / 1_000_000:0.00} ms"
        : ns >= 1_000 ? $"{ns / 1_000:0.00} µs"
        : $"{ns:0} ns";

    private static string Bytes(long bytes) =>
        bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024):0.00} MB"
        : bytes >= 1024 ? $"{bytes / 1024.0:0.0} KB"
        : $"{bytes} B";
}
