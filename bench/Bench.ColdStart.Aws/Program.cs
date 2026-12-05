// Cold-start probe for the AWS SDK; see bench/Bench.ColdStart/Probe.cs.

using Amazon.DynamoDBv2.Model;
using Bench;
using Bench.ColdStart;

return await Probe.RunAsync(
    args,
    transport =>
    {
        var client = Clients.CreateAws(transport);
        var request = new GetItemRequest
        {
            TableName = "bench",
            Key = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new AttributeValue { S = "q100" },
                ["sk"] = new AttributeValue { N = "42" },
            },
        };
        return (client, async () => (await client.GetItemAsync(request)).Item);
    }
);
