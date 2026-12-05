// Cold start: runs each published probe as a fresh process, many times, and reports wall time,
// the in-process time to construct the client and make its first call, and assembly sizes.
//
//   dotnet run --project bench/Bench.ColdStart -c Release -- \
//       --aws <publish dir> --nsmithy <publish dir> [--runs 30] [--out bench/results/coldstart.md]
//
// `just bench-coldstart` publishes the probes and runs this.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Bench;

var runs = 30;
const int warmup = 3;
string? awsDir = null;
string? nsDir = null;
string? output = null;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--runs":
            runs = int.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        case "--aws":
            awsDir = Path.GetFullPath(args[++i]);
            break;
        case "--nsmithy":
            nsDir = Path.GetFullPath(args[++i]);
            break;
        case "--out":
            output = Path.GetFullPath(args[++i]);
            break;
        default:
            Console.Error.WriteLine($"unknown argument {args[i]}");
            return 2;
    }
}

if (awsDir is null || nsDir is null)
{
    Console.Error.WriteLine("usage: --aws <publish dir> --nsmithy <publish dir> [--runs N] [--out FILE]");
    return 2;
}

var probes = new[]
{
    new ProbeApp(Clients.AwsSdk, awsDir, "Bench.ColdStart.Aws"),
    new ProbeApp(Clients.NSmithy, nsDir, "Bench.ColdStart.NSmithy"),
};

// Same gate as Bench.Micro, run here in the parent so its work stays out of the timed child
// processes: no cold-start numbers unless both SDKs do the same work on every scenario.
var failed = (await ParityGate.CheckAllAsync()).Where(r => !r.Passed).ToList();
if (failed.Count > 0)
{
    Console.Error.WriteLine("Parity failed; not measuring cold start.");
    foreach (var result in failed)
        Console.Error.WriteLine($"  {result.Scenario}:\n    " + string.Join("\n    ", result.Failures));
    return 1;
}

Console.WriteLine($"Parity passed for {Scenarios.All.Count} scenarios.");

// The probes replay the captured GetItem hit, from a plain file so reading it costs them nothing
// SDK-specific.
var bodyFile = Path.Combine(Path.GetTempPath(), $"bench-coldstart-{Environment.ProcessId}.json");
await File.WriteAllTextAsync(bodyFile, Golden.Load("get-item-hit").Response.Body);

try
{
    // Untimed runs first, so every timed run finds the files in the OS cache.
    foreach (var probe in probes)
    {
        for (var i = 0; i < warmup; i++)
        {
            Run(probe, bodyFile, noop: false);
            Run(probe, bodyFile, noop: true);
        }
    }

    // Interleaved, alternating which SDK goes first, so drift hits both alike.
    var samples = probes.ToDictionary(p => p.Name, _ => new List<Sample>());
    var floors = probes.ToDictionary(p => p.Name, _ => new List<Sample>());
    for (var round = 0; round < runs; round++)
    {
        var order = round % 2 == 0 ? probes : probes.Reverse().ToArray();
        foreach (var probe in order)
        {
            samples[probe.Name].Add(Run(probe, bodyFile, noop: false));
            floors[probe.Name].Add(Run(probe, bodyFile, noop: true));
        }

        Console.Write($"\rround {round + 1}/{runs}");
    }

    Console.WriteLine();
    var report = Render(probes, samples, floors, runs);
    Console.WriteLine(report);
    if (output is not null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        await File.WriteAllTextAsync(output, report);
        Console.WriteLine($"wrote {output}");
    }

    return 0;
}
finally
{
    File.Delete(bodyFile);
}

static Sample Run(ProbeApp probe, string bodyFile, bool noop)
{
    var start = new ProcessStartInfo(probe.Executable)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };
    start.ArgumentList.Add(bodyFile);
    if (noop)
        start.ArgumentList.Add("--noop");

    var watch = Stopwatch.StartNew();
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"could not start {probe.Executable}");
    var stdout = process.StandardOutput.ReadToEnd();
    var stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    var wall = watch.Elapsed;

    var match = Regex.Match(stdout, @"construct_us=(\d+) first_call_us=(\d+)");
    if (process.ExitCode != 0 || !match.Success)
        throw new InvalidOperationException($"{probe.Name} probe failed ({process.ExitCode}): {stdout}{stderr}");

    return new Sample(
        wall.TotalMilliseconds,
        double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) / 1000,
        double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) / 1000
    );
}

static string Render(
    ProbeApp[] probes,
    Dictionary<string, List<Sample>> samples,
    Dictionary<string, List<Sample>> floors,
    int runs
)
{
    var inv = CultureInfo.InvariantCulture;
    var sb = new StringBuilder();
    sb.AppendLine("# Cold start: AWS SDK vs NSmithy, DynamoDB client");
    sb.AppendLine();
    sb.AppendLine(
        $"Each run is a new process: start the runtime, construct the client, make one GetItem call over the replay transport, exit. "
            + $"{runs} timed runs per probe after {warmup} untimed ones, interleaved. "
            + "`noop` runs the same app but exits before touching the SDK: the runtime start-up floor."
    );
    sb.AppendLine();
    sb.AppendLine("Times in milliseconds: median (p10–p90).");
    sb.AppendLine();
    sb.AppendLine("| Measure | " + string.Join(" | ", probes.Select(p => p.Name)) + " | Ratio (AWS SDK / NSmithy) |");
    sb.AppendLine("| --- | " + string.Join(" | ", probes.Select(_ => "---:")) + " | ---: |");
    Row("Process wall time", s => s.WallMs, samples);
    Row("Process wall time, noop", s => s.WallMs, floors);
    RowDelta("Wall time above noop (medians)");
    Row("Construct client (in process)", s => s.ConstructMs, samples);
    Row("First call (in process)", s => s.FirstCallMs, samples);
    Row("Construct + first call", s => s.ConstructMs + s.FirstCallMs, samples);
    sb.AppendLine();

    sb.AppendLine("## Assembly sizes");
    sb.AppendLine();
    sb.AppendLine("Framework-dependent `dotnet publish -c Release` of each probe, not trimmed. Every assembly besides the probe's own:");
    sb.AppendLine();
    sb.AppendLine("| Client | Assembly | Version | Size |");
    sb.AppendLine("| --- | --- | --- | ---: |");
    var totals = new Dictionary<string, long>();
    foreach (var probe in probes)
    {
        long total = 0;
        foreach (var file in probe.Dependencies())
        {
            var size = new FileInfo(file).Length;
            total += size;
            var version = FileVersionInfo.GetVersionInfo(file).FileVersion ?? "";
            sb.AppendLine($"| {probe.Name} | {Path.GetFileName(file)} | {version} | {Kb(size)} |");
        }

        totals[probe.Name] = total;
        sb.AppendLine($"| **{probe.Name}** | **total** | | **{Kb(total)}** |");
    }

    sb.AppendLine();
    sb.AppendLine(
        string.Create(inv, $"AWS SDK / NSmithy total size: {(double)totals[Clients.AwsSdk] / totals[Clients.NSmithy]:0.00}x.")
    );
    sb.AppendLine();
    sb.AppendLine("## Environment");
    sb.AppendLine();
    sb.AppendLine("```");
    sb.AppendLine($"OS:       {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
    sb.AppendLine($"CPU:      {Cpu()}, {Environment.ProcessorCount} logical cores");
    sb.AppendLine($"Runtime:  {RuntimeInformation.FrameworkDescription} (probes run on the shared runtime, default settings)");
    sb.AppendLine($"Date:     {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
    sb.AppendLine("```");
    return sb.ToString();

    void Row(string label, Func<Sample, double> pick, Dictionary<string, List<Sample>> from)
    {
        var cells = probes.Select(p => Stats(from[p.Name].Select(pick))).ToList();
        var ratio = cells[0].Median / cells[1].Median;
        sb.AppendLine(
            string.Create(
                inv,
                $"| {label} | {string.Join(" | ", cells.Select(c => $"{c.Median:0.0} ({c.P10:0.0}–{c.P90:0.0})"))} | {ratio:0.00}x |"
            )
        );
    }

    void RowDelta(string label)
    {
        var deltas = probes
            .Select(p => Stats(samples[p.Name].Select(s => s.WallMs)).Median - Stats(floors[p.Name].Select(s => s.WallMs)).Median)
            .ToList();
        sb.AppendLine(
            string.Create(
                inv,
                $"| {label} | {string.Join(" | ", deltas.Select(d => $"{d:0.0}"))} | {deltas[0] / deltas[1]:0.00}x |"
            )
        );
    }

    static string Kb(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:N0} KB");
}

static (double Median, double P10, double P90) Stats(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return (Percentile(sorted, 0.5), Percentile(sorted, 0.1), Percentile(sorted, 0.9));

    static double Percentile(double[] sorted, double p)
    {
        var rank = p * (sorted.Length - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }
}

static string Cpu()
{
    try
    {
        if (OperatingSystem.IsMacOS())
        {
            using var p = Process.Start(new ProcessStartInfo("sysctl", "-n machdep.cpu.brand_string") { RedirectStandardOutput = true })!;
            var text = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            return text;
        }

        if (OperatingSystem.IsLinux())
        {
            var line = File.ReadLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal));
            if (line is not null)
                return line[(line.IndexOf(':') + 1)..].Trim();
        }
    }
    catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { }

    return RuntimeInformation.ProcessArchitecture.ToString();
}

sealed record Sample(double WallMs, double ConstructMs, double FirstCallMs);

sealed record ProbeApp(string Name, string Directory, string AssemblyName)
{
    public string Executable =>
        Path.Combine(Directory, OperatingSystem.IsWindows() ? AssemblyName + ".exe" : AssemblyName);

    public IEnumerable<string> Dependencies() =>
        System.IO.Directory.EnumerateFiles(Directory, "*.dll")
            .Where(f => Path.GetFileNameWithoutExtension(f) != AssemblyName)
            .Order(StringComparer.Ordinal);
}
