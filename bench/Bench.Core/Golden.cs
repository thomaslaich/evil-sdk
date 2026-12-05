using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Bench;

/// <summary>
/// One captured exchange with LocalStack: the request the reference client sent, reduced to the
/// parts that define it, and the response exactly as it came back.
/// </summary>
public sealed record Golden(
    [property: JsonPropertyName("scenario")] string Scenario,
    [property: JsonPropertyName("request")] WireRequest Request,
    [property: JsonPropertyName("response")] GoldenResponse Response
)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary><c>bench/golden/</c>, found by walking up from the running assembly.</summary>
    public static string Directory
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable("BENCH_GOLDEN_DIR");
            if (!string.IsNullOrEmpty(overridden))
                return overridden;

            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "bench", "golden");
                if (File.Exists(Path.Combine(dir.FullName, "services.txt")))
                    return candidate;
            }

            throw new InvalidOperationException(
                "Cannot find bench/golden/ above " + AppContext.BaseDirectory + "; set BENCH_GOLDEN_DIR."
            );
        }
    }

    public static string PathFor(string scenario) => System.IO.Path.Combine(Directory, scenario + ".json");

    private static readonly Dictionary<string, Golden> Cache = new();

    public static Golden Load(string scenario)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(scenario, out var cached))
                return cached;

            var path = PathFor(scenario);
            if (!File.Exists(path))
                throw new FileNotFoundException(
                    $"No golden capture for '{scenario}'; run `just bench-capture` against LocalStack.",
                    path
                );

            var golden = LoadFrom(path);
            Cache[scenario] = golden;
            return golden;
        }
    }

    /// <summary>Reads a golden file from any path, uncached.</summary>
    public static Golden LoadFrom(string path) =>
        JsonSerializer.Deserialize<Golden>(File.ReadAllText(path), JsonOptions)
        ?? throw new InvalidOperationException($"{path} deserialized to null.");

    public void Save()
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(PathFor(Scenario), JsonSerializer.Serialize(this, JsonOptions) + "\n");
    }
}

public sealed record GoldenResponse(
    [property: JsonPropertyName("status")] int Status,
    [property: JsonPropertyName("headers")] SortedDictionary<string, string> Headers,
    [property: JsonPropertyName("body")] string Body
)
{
    /// <summary>The response headers the capture keeps; the rest are LocalStack transport noise.</summary>
    public static readonly string[] KeptHeaders = ["Content-Type", "x-amz-crc32", "x-amzn-RequestId"];

    [JsonIgnore]
    public string ContentType => Headers.TryGetValue("Content-Type", out var value) ? value : "application/x-amz-json-1.0";

    [JsonIgnore]
    public JsonNode? ParsedBody => Body.Length == 0 ? null : JsonNode.Parse(Body);
}
