using Com.Amazonaws.Dynamodb;
using NSmithy.Aws;

namespace Bench;

public static partial class Clients
{
    /// <summary>The generated client over <paramref name="handler"/>, or over the network to <paramref name="endpoint"/>.</summary>
    public static NSmithyClient CreateNSmithy(HttpMessageHandler handler, Uri? endpoint = null)
    {
        // RetryStrategy stays null: that is NSmithy's "no retries".
        var config = new DynamoDB20120810ClientConfig { Region = Region, Endpoint = endpoint };
        config.AuthSchemes.Add(
            new AwsSigV4AuthScheme(new StaticAwsCredentialsProvider(new AwsCredentials(AccessKey, SecretKey)))
        );
        var http = new HttpClient(handler, disposeHandler: false);
        return new NSmithyClient(new DynamoDB20120810Client(http, config), http);
    }
}

/// <summary>The generated client plus the <see cref="HttpClient"/> it was given, which it does not own.</summary>
public sealed class NSmithyClient(DynamoDB20120810Client client, HttpClient http) : IDisposable
{
    public DynamoDB20120810Client Client { get; } = client;

    public void Dispose()
    {
        Client.Dispose();
        http.Dispose();
    }
}
