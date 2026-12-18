# Cold start: AWS SDK vs NSmithy, DynamoDB client

Each run is a new process: start the runtime, construct the client, make one GetItem call over the replay transport, exit. 30 timed runs per probe after 3 untimed ones, interleaved. `noop` runs the same app but exits before touching the SDK: the runtime start-up floor.

Times in milliseconds: median (p10–p90).

| Measure | aws-sdk | nsmithy | Ratio (AWS SDK / NSmithy) |
| --- | ---: | ---: | ---: |
| Process wall time | 93.6 (92.2–96.0) | 156.6 (155.2–158.9) | 0.60x |
| Process wall time, noop | 30.8 (30.2–33.6) | 31.2 (30.4–33.4) | 0.99x |
| Wall time above noop (medians) | 62.9 | 125.5 | 0.50x |
| Construct client (in process) | 27.3 (26.8–28.1) | 100.7 (100.1–102.3) | 0.27x |
| First call (in process) | 34.2 (33.6–35.3) | 23.8 (23.4–24.4) | 1.44x |
| Construct + first call | 61.5 (60.6–63.3) | 124.6 (123.5–126.2) | 0.49x |

## Assembly sizes

Framework-dependent `dotnet publish -c Release` of each probe, not trimmed. Every assembly besides the probe's own:

| Client | Assembly | Version | Size |
| --- | --- | --- | ---: |
| aws-sdk | AWSSDK.Core.dll | 4.1.1.3 | 1,082 KB |
| aws-sdk | AWSSDK.DynamoDBv2.dll | 4.1.0.4 | 1,175 KB |
| aws-sdk | AWSSDK.Extensions.Numerics.dll | 4.1.0.0 | 45 KB |
| aws-sdk | System.IO.Hashing.dll | 11.0.26.53018 | 71 KB |
| **aws-sdk** | **total** | | **2,373 KB** |
| nsmithy | NSmithy.Aws.Dynamodb.dll | 1.0.0.0 | 1,508 KB |
| nsmithy | NSmithy.Aws.dll | 0.25.0.0 | 141 KB |
| nsmithy | NSmithy.Client.dll | 0.25.0.0 | 118 KB |
| nsmithy | NSmithy.Codecs.Json.dll | 0.25.0.0 | 36 KB |
| nsmithy | NSmithy.Core.dll | 0.25.0.0 | 116 KB |
| nsmithy | NSmithy.Http.dll | 0.25.0.0 | 50 KB |
| nsmithy | NSmithy.Protocols.AwsJson.dll | 0.25.0.0 | 17 KB |
| nsmithy | System.IO.Hashing.dll | 10.0.25.52411 | 55 KB |
| **nsmithy** | **total** | | **2,039 KB** |

AWS SDK / NSmithy total size: 1.16x.

## Environment

```
OS:       macOS 26.5.1 (Arm64)
CPU:      Apple M5 Max, 18 logical cores
Runtime:  .NET 10.0.15 (probes run on the shared runtime, default settings)
Date:     2026-12-18 08:24 UTC
```
