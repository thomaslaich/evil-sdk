using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Bench;

/// <summary>
/// A request reduced to what the parity gate compares.
/// </summary>
/// <remarks>
/// SigV4 makes the bytes of two clients differ (signing time, and so the signature), so requests
/// are compared on what defines them: method, path, query, <c>X-Amz-Target</c>, the
/// <c>Content-Type</c> media type, and the body as parsed JSON. Authorization, X-Amz-Date,
/// User-Agent, amz-sdk-* and header order are ignored. The host is kept to check that both clients
/// resolved the same endpoint from the rules, but is not part of the golden capture: the capture
/// ran against LocalStack.
/// </remarks>
public sealed record WireRequest(
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("target")] string? Target,
    [property: JsonPropertyName("contentType")] string? ContentType,
    [property: JsonPropertyName("body")] JsonNode? Body
)
{
    [JsonIgnore]
    public string? Host { get; init; }

    /// <summary>The Authorization scheme, such as AWS4-HMAC-SHA256; null when unsigned.</summary>
    [JsonIgnore]
    public string? AuthScheme { get; init; }

    public static WireRequest From(HttpRequestMessage request, byte[] body)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = request.RequestUri ?? throw new InvalidOperationException("Request has no URI.");
        request.Headers.TryGetValues("X-Amz-Target", out var targets);
        var mediaType = request.Content?.Headers.ContentType?.MediaType;

        JsonNode? parsed = null;
        if (body.Length > 0)
        {
            try
            {
                parsed = JsonNode.Parse(body);
            }
            catch (System.Text.Json.JsonException)
            {
                parsed = JsonValue.Create("<non-JSON body> " + Encoding.UTF8.GetString(body));
            }
        }

        return new WireRequest(
            request.Method.Method,
            uri.AbsolutePath,
            uri.Query.TrimStart('?'),
            targets?.FirstOrDefault(),
            mediaType,
            parsed
        )
        {
            Host = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}",
            AuthScheme = request.Headers.TryGetValues("Authorization", out var auth)
                ? auth.First().Split(' ')[0]
                : null,
        };
    }

    /// <summary>Differences from <paramref name="expected"/>, one line each; empty when equivalent.</summary>
    public IReadOnlyList<string> DiffFrom(WireRequest expected)
    {
        var diffs = new List<string>();
        Check("method", expected.Method, Method);
        Check("path", expected.Path, Path);
        Check("query", expected.Query, Query);
        Check("X-Amz-Target", expected.Target, Target);
        Check(
            "Content-Type media type",
            expected.ContentType?.ToLowerInvariant(),
            ContentType?.ToLowerInvariant()
        );
        foreach (var diff in JsonDiff.Compare(expected.Body, Body, "body"))
            diffs.Add(diff);
        return diffs;

        void Check(string what, string? want, string? got)
        {
            if (!string.Equals(want, got, StringComparison.Ordinal))
                diffs.Add($"{what}: expected '{want}', got '{got}'");
        }
    }
}
