namespace Bench;

/// <summary>
/// Builds both clients with the same work to do. Every setting here is listed, with its reason,
/// in bench/README.md; change both together. The SDK-specific halves live in Clients.Aws.cs and
/// Clients.NSmithy.cs, so each cold-start probe can link only its own.
/// </summary>
public static partial class Clients
{
    public const string AwsSdk = "aws-sdk";
    public const string NSmithy = "nsmithy";

    public static readonly string[] Names = [AwsSdk, NSmithy];

    /// <summary>Both clients resolve their endpoint from the rules for this region.</summary>
    public const string Region = "us-east-1";

    public const string AccessKey = "test";
    public const string SecretKey = "test";
}
