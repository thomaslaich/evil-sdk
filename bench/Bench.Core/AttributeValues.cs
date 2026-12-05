using System.Text.Json.Nodes;
using AwsAv = Amazon.DynamoDBv2.Model.AttributeValue;
using NsAv = Com.Amazonaws.Dynamodb.AttributeValue;

namespace Bench;

/// <summary>
/// Converts between DynamoDB's wire form of an AttributeValue (as a <see cref="JsonNode"/>) and
/// each SDK's model. The wire form is also the canonical form parity compares parsed results in.
/// </summary>
public static class AttributeValues
{
    // ---- wire form -> SDK models (scenario setup only, never timed) ----

    public static Dictionary<string, AwsAv> ToAwsMap(JsonObject map) =>
        map.ToDictionary(p => p.Key, p => ToAws(p.Value!.AsObject()));

    public static Dictionary<string, NsAv> ToNsMap(JsonObject map) =>
        map.ToDictionary(p => p.Key, p => ToNs(p.Value!.AsObject()));

    public static AwsAv ToAws(JsonObject value)
    {
        var (kind, v) = Single(value);
        return kind switch
        {
            "S" => new AwsAv { S = v.GetValue<string>() },
            "N" => new AwsAv { N = v.GetValue<string>() },
            "B" => new AwsAv { B = new MemoryStream(Convert.FromBase64String(v.GetValue<string>())) },
            "BOOL" => new AwsAv { BOOL = v.GetValue<bool>() },
            "NULL" => new AwsAv { NULL = v.GetValue<bool>() },
            "SS" => new AwsAv { SS = v.AsArray().Select(x => x!.GetValue<string>()).ToList() },
            "NS" => new AwsAv { NS = v.AsArray().Select(x => x!.GetValue<string>()).ToList() },
            "L" => new AwsAv { L = v.AsArray().Select(x => ToAws(x!.AsObject())).ToList() },
            "M" => new AwsAv { M = ToAwsMap(v.AsObject()) },
            _ => throw new NotSupportedException($"AttributeValue kind {kind}"),
        };
    }

    public static NsAv ToNs(JsonObject value)
    {
        var (kind, v) = Single(value);
        return kind switch
        {
            "S" => NsAv.FromS(v.GetValue<string>()),
            "N" => NsAv.FromN(v.GetValue<string>()),
            "B" => NsAv.FromB(Convert.FromBase64String(v.GetValue<string>())),
            "BOOL" => NsAv.FromBOOL(v.GetValue<bool>()),
            "NULL" => NsAv.FromNULL(v.GetValue<bool>()),
            "SS" => NsAv.FromSS(v.AsArray().Select(x => x!.GetValue<string>()).ToList()),
            "NS" => NsAv.FromNS(v.AsArray().Select(x => x!.GetValue<string>()).ToList()),
            "L" => NsAv.FromL(v.AsArray().Select(x => ToNs(x!.AsObject())).ToList()),
            "M" => NsAv.FromM(ToNsMap(v.AsObject())),
            _ => throw new NotSupportedException($"AttributeValue kind {kind}"),
        };
    }

    private static (string Kind, JsonNode Value) Single(JsonObject value)
    {
        if (value.Count != 1)
            throw new ArgumentException($"An AttributeValue has exactly one member: {value.ToJsonString()}");
        var only = value.First();
        return (only.Key, only.Value!);
    }

    // ---- SDK models -> wire form (parity only, never timed) ----

    public static JsonObject? FromAwsMap(IDictionary<string, AwsAv>? map)
    {
        if (map is null)
            return null;
        var result = new JsonObject();
        foreach (var (name, value) in map)
            result[name] = FromAws(value);
        return result;
    }

    public static JsonObject? FromNsMap(IReadOnlyDictionary<string, NsAv>? map)
    {
        if (map is null)
            return null;
        var result = new JsonObject();
        foreach (var (name, value) in map)
            result[name] = FromNs(value);
        return result;
    }

    /// <summary>
    /// The AWS SDK models an AttributeValue as a class with one nullable property per kind; the
    /// first one set wins, and more than one set is reported as a mismatch.
    /// </summary>
    public static JsonObject FromAws(AwsAv value)
    {
        var result = new JsonObject();
        if (value.S is not null)
            result["S"] = value.S;
        if (value.N is not null)
            result["N"] = value.N;
        if (value.B is not null)
            result["B"] = Convert.ToBase64String(value.B.ToArray());
        if (value.BOOL is not null)
            result["BOOL"] = value.BOOL.Value;
        if (value.NULL is not null)
            result["NULL"] = value.NULL.Value;
        if (value.SS is not null)
            result["SS"] = new JsonArray(value.SS.Select(s => (JsonNode?)s).ToArray());
        if (value.NS is not null)
            result["NS"] = new JsonArray(value.NS.Select(s => (JsonNode?)s).ToArray());
        if (value.BS is not null)
            result["BS"] = new JsonArray(value.BS.Select(b => (JsonNode?)Convert.ToBase64String(b.ToArray())).ToArray());
        if (value.L is not null)
            result["L"] = new JsonArray(value.L.Select(x => (JsonNode?)FromAws(x)).ToArray());
        if (value.M is not null)
            result["M"] = FromAwsMap(value.M);
        return result;
    }

    public static JsonObject FromNs(NsAv value) =>
        value switch
        {
            NsAv.S s => new JsonObject { ["S"] = s.Value },
            NsAv.N n => new JsonObject { ["N"] = n.Value },
            NsAv.B b => new JsonObject { ["B"] = Convert.ToBase64String(b.Value) },
            NsAv.BOOL b => new JsonObject { ["BOOL"] = b.Value },
            NsAv.NULL n => new JsonObject { ["NULL"] = n.Value },
            NsAv.SS ss => new JsonObject { ["SS"] = new JsonArray(ss.Value.Select(s => (JsonNode?)s).ToArray()) },
            NsAv.NS ns => new JsonObject { ["NS"] = new JsonArray(ns.Value.Select(s => (JsonNode?)s).ToArray()) },
            NsAv.BS bs => new JsonObject
            {
                ["BS"] = new JsonArray(bs.Value.Select(b => (JsonNode?)Convert.ToBase64String(b)).ToArray()),
            },
            NsAv.L l => new JsonObject { ["L"] = new JsonArray(l.Value.Select(x => (JsonNode?)FromNs(x)).ToArray()) },
            NsAv.M m => new JsonObject { ["M"] = FromNsMap(m.Value) },
            NsAv.Unknown u => new JsonObject { ["<unknown>"] = u.Tag },
            _ => throw new NotSupportedException(value.GetType().Name),
        };
}
