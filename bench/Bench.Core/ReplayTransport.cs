using System.Net;
using System.Text;

namespace Bench;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers every request with one captured response, so
/// no socket is opened in the timed path.
/// </summary>
/// <remarks>
/// <para>
/// The handler reads the request body to the end on purpose: a client that deferred serialization
/// would otherwise never pay for it. Each call gets a fresh <see cref="HttpResponseMessage"/> over
/// the same byte array, as a socket handler would give a fresh one over the network buffer.
/// </para>
/// <para>
/// The captured <c>x-amz-crc32</c> header is replayed with the rest, so both SDKs validate the
/// body against it in the timed path, as they would against DynamoDB. The parity tests check that
/// each SDK fails the call when the checksum is wrong.
/// </para>
/// </remarks>
public sealed class ReplayTransport : HttpMessageHandler
{
    private readonly int status;
    private readonly byte[] body;
    private readonly string contentType;
    private readonly (string Name, string Value)[] headers;
    private readonly List<WireRequest>? captures;

    public ReplayTransport(GoldenResponse response, bool record = false)
    {
        ArgumentNullException.ThrowIfNull(response);
        status = response.Status;
        body = Encoding.UTF8.GetBytes(response.Body);
        contentType = response.ContentType;
        headers = response
            .Headers.Where(h => !h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            .Select(h => (h.Key, h.Value))
            .ToArray();
        captures = record ? [] : null;
    }

    /// <summary>Requests seen so far, when recording.</summary>
    public IReadOnlyList<WireRequest> Captures =>
        captures ?? throw new InvalidOperationException("This transport was not recording.");

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var sent = request.Content is null
            ? []
            : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);

        captures?.Add(WireRequest.From(request, sent));

        var response = new HttpResponseMessage((HttpStatusCode)status)
        {
            RequestMessage = request,
            Content = new ByteArrayContent(body),
        };
        response.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        foreach (var (name, value) in headers)
            response.Headers.TryAddWithoutValidation(name, value);

        return response;
    }
}
