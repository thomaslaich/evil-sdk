using System.Globalization;
using System.Text.Json.Nodes;

namespace Bench;

/// <summary>
/// The table and items the scenarios read and write, written once in DynamoDB's wire form
/// (<c>{"S": "..."}</c> and so on) and converted to each SDK's model by <see cref="AttributeValues"/>.
/// </summary>
public static class Data
{
    public const string Table = "bench";
    public const string MissingTable = "bench-missing";
    public const string PartitionKey = "pk";
    public const string SortKey = "sk";

    /// <summary>Query partitions and their sizes; GetItem and BatchGetItem read from <c>q100</c>.</summary>
    public static readonly (string Pk, int Count)[] Partitions = [("q1", 1), ("q100", 100), ("q1000", 1000)];

    public const string GetPartition = "q100";
    public const int GetHitSk = 42;
    public const int GetMissSk = 100_000;
    public const int BatchGetKeys = 25;
    public const string PutPartition = "put";

    /// <summary>
    /// One item with every attribute kind the scenarios cover: S, N (integer and decimal), B,
    /// BOOL, L, M (nested twice) and SS. About 400 bytes on the wire.
    /// </summary>
    public static JsonObject Item(string pk, int i)
    {
        var blob = new byte[32];
        for (var b = 0; b < blob.Length; b++)
            blob[b] = (byte)((i * 31 + b * 7) & 0xFF);

        return new JsonObject
        {
            [PartitionKey] = S(pk),
            [SortKey] = N(i.ToString(CultureInfo.InvariantCulture)),
            ["name"] = S($"item-{i:D5} — widget"),
            ["price"] = N($"{i * 37 % 10000 / 100}.{i * 37 % 100:D2}"),
            ["blob"] = new JsonObject { ["B"] = Convert.ToBase64String(blob) },
            ["active"] = new JsonObject { ["BOOL"] = i % 2 == 0 },
            ["tags"] = new JsonObject { ["SS"] = new JsonArray($"t{i % 7}", $"t{i % 11 + 7}", "common") },
            ["dims"] = new JsonObject
            {
                ["L"] = new JsonArray(
                    N((i % 50).ToString(CultureInfo.InvariantCulture)),
                    N((i % 50 * 2).ToString(CultureInfo.InvariantCulture)),
                    S("cm")
                ),
            },
            ["attrs"] = new JsonObject
            {
                ["M"] = new JsonObject
                {
                    ["color"] = S(Colors[i % Colors.Length]),
                    ["size"] = N((i % 5).ToString(CultureInfo.InvariantCulture)),
                    ["nested"] = new JsonObject
                    {
                        ["M"] = new JsonObject
                        {
                            ["flag"] = new JsonObject { ["BOOL"] = i % 3 == 0 },
                            ["label"] = S($"L{i % 13}"),
                        },
                    },
                },
            },
        };
    }

    public static JsonObject Key(string pk, int sk) =>
        new() { [PartitionKey] = S(pk), [SortKey] = N(sk.ToString(CultureInfo.InvariantCulture)) };

    private static readonly string[] Colors = ["red", "green", "blue", "black", "white"];

    private static JsonObject S(string value) => new() { ["S"] = value };

    private static JsonObject N(string value) => new() { ["N"] = value };
}
