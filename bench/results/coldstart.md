# Cold start: AWS SDK vs NSmithy, DynamoDB client

Each run is a new process: start the runtime, construct the client, make one GetItem call over the replay transport, exit. 30 timed runs per probe after 3 untimed ones, interleaved. `noop` runs the same app but exits before touching the SDK: the runtime start-up floor.

Times in milliseconds: median (p10–p90).

| Measure | aws-sdk | nsmithy | Ratio (AWS SDK / NSmithy) |
| --- | ---: | ---: | ---: |
| Process wall time | 91.8 (90.9–93.1) | 160.0 (158.3–162.8) | 0.57x |
| Process wall time, noop | 29.8 (29.5–30.6) | 30.3 (29.6–30.7) | 0.98x |
| Wall time above noop (medians) | 62.0 | 129.7 | 0.48x |
| Construct client (in process) | 26.7 (26.2–27.1) | 101.4 (100.5–102.9) | 0.26x |
| First call (in process) | 34.2 (33.3–34.7) | 27.8 (27.4–28.3) | 1.23x |
| Construct + first call | 60.9 (59.8–61.6) | 129.0 (128.1–131.1) | 0.47x |

## Assembly sizes

Framework-dependent `dotnet publish -c Release` of each probe, not trimmed. Every assembly besides the probe's own:

| Client | Assembly | Version | Size |
| --- | --- | --- | ---: |
| aws-sdk | AWSSDK.Core.dll | 4.1.1.3 | 1,082 KB |
| aws-sdk | AWSSDK.DynamoDBv2.dll | 4.1.0.4 | 1,175 KB |
| aws-sdk | AWSSDK.Extensions.Numerics.dll | 4.1.0.0 | 45 KB |
| aws-sdk | System.IO.Hashing.dll | 11.0.26.53018 | 71 KB |
| **aws-sdk** | **total** | | **2,373 KB** |
| nsmithy | NSmithy.Aws.Dynamodb.dll | 1.0.0.0 | 1,520 KB |
| nsmithy | NSmithy.Aws.dll | 0.24.0.0 | 140 KB |
| nsmithy | NSmithy.Client.dll | 0.24.0.0 | 104 KB |
| nsmithy | NSmithy.Codecs.Json.dll | 0.24.0.0 | 35 KB |
| nsmithy | NSmithy.Core.dll | 0.24.0.0 | 112 KB |
| nsmithy | NSmithy.Http.dll | 0.24.0.0 | 59 KB |
| nsmithy | NSmithy.Protocols.AwsJson.dll | 0.24.0.0 | 18 KB |
| nsmithy | System.IO.Hashing.dll | 10.0.25.52411 | 55 KB |
| **nsmithy** | **total** | | **2,044 KB** |

AWS SDK / NSmithy total size: 1.16x.

## Environment

```
OS:       macOS 26.5.1 (Arm64)
CPU:      Apple M5 Max, 18 logical cores
Runtime:  .NET 10.0.15 (probes run on the shared runtime, default settings)
Date:     2026-12-06 17:24 UTC
```
