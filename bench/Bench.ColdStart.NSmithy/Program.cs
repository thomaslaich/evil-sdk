// Cold-start probe for the NSmithy client; see bench/Bench.ColdStart/Probe.cs.

using Bench;
using Bench.ColdStart;
using Com.Amazonaws.Dynamodb;

return await Probe.RunAsync(
    args,
    transport =>
    {
        var client = Clients.CreateNSmithy(transport);
        var input = new GetItemInput(
            TableName: "bench",
            Key: new Dictionary<string, AttributeValue>
            {
                ["pk"] = AttributeValue.FromS("q100"),
                ["sk"] = AttributeValue.FromN("42"),
            }
        );
        return (client, async () => (await client.Client.GetItemAsync(input)).Item!);
    }
);
