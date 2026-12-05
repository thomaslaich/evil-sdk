using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;

namespace Bench;

public static partial class Clients
{
    /// <summary>The official SDK over <paramref name="handler"/>, or over the network to <paramref name="serviceUrl"/>.</summary>
    public static AmazonDynamoDBClient CreateAws(HttpMessageHandler handler, Uri? serviceUrl = null)
    {
        var config = new AmazonDynamoDBConfig
        {
            // Retries off: the stub never fails transiently, but the retry machinery is not free.
            MaxErrorRetry = 0,
            // A separate budget (default 10) for connection-reset style transport errors, which
            // does not count against MaxErrorRetry. Zero, so a transport failure is one send.
            MaxStaleConnectionRetries = 0,
            RetryMode = RequestRetryMode.Standard,
            // DynamoDB models no httpChecksum, so this is the default behaviour made explicit.
            // The x-amz-crc32 check is a separate, unconditional one; see ReplayTransport.
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            HttpClientFactory = new FixedHttpClientFactory(handler),
        };
        if (serviceUrl is null)
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(Region);
        }
        else
        {
            config.ServiceURL = serviceUrl.ToString();
            config.AuthenticationRegion = Region;
        }

        return new AmazonDynamoDBClient(new BasicAWSCredentials(AccessKey, SecretKey), config);
    }

    /// <summary>
    /// Hands the AWS SDK one <see cref="HttpClient"/> over the given handler. SDK-side caching is
    /// off and the client is never disposed after use, so the same instance serves every call.
    /// </summary>
    private sealed class FixedHttpClientFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        private readonly HttpClient client = new(handler, disposeHandler: false);

        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => client;

        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => false;
    }
}
