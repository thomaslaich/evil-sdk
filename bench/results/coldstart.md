# Cold start: AWS SDK vs NSmithy, DynamoDB client

Each run is a new process: start the runtime, construct the client, make one GetItem call over the replay transport, exit. 30 timed runs per probe after 3 untimed ones, interleaved. `noop` runs the same app but exits before touching the SDK: the runtime start-up floor.

Times in milliseconds: median (p10–p90).

| Measure | aws-sdk | nsmithy | Ratio (AWS SDK / NSmithy) |
| --- | ---: | ---: | ---: |
| Process wall time | 86.8 (86.3–88.3) | 162.0 (161.3–163.4) | 0.54x |
| Process wall time, noop | 28.5 (28.0–29.2) | 28.7 (28.3–29.3) | 0.99x |
| Wall time above noop (medians) | 58.2 | 133.2 | 0.44x |
| Construct client (in process) | 25.5 (25.2–25.8) | 107.7 (107.0–108.6) | 0.24x |
| First call (in process) | 31.9 (31.6–32.2) | 24.7 (24.5–24.9) | 1.29x |
| Construct + first call | 57.4 (57.0–57.8) | 132.3 (131.7–133.3) | 0.43x |

## Assembly sizes

Framework-dependent `dotnet publish -c Release` of each probe, not trimmed. Every assembly besides the probe's own:

| Client | Assembly | Version | Size |
| --- | --- | --- | ---: |
| aws-sdk | AWSSDK.Core.dll | 4.1.1.3 | 1,082 KB |
| aws-sdk | AWSSDK.DynamoDBv2.dll | 4.1.0.4 | 1,175 KB |
| aws-sdk | AWSSDK.Extensions.Numerics.dll | 4.1.0.0 | 45 KB |
| aws-sdk | System.IO.Hashing.dll | 11.0.26.53018 | 71 KB |
| **aws-sdk** | **total** | | **2,373 KB** |
| nsmithy | NSmithy.Aws.Dynamodb.dll | 1.0.0.0 | 1,573 KB |
| nsmithy | NSmithy.Aws.dll | 0.23.0.0 | 120 KB |
| nsmithy | NSmithy.Client.dll | 0.23.0.0 | 100 KB |
| nsmithy | NSmithy.Codecs.Json.dll | 0.23.0.0 | 36 KB |
| nsmithy | NSmithy.Core.dll | 0.23.0.0 | 112 KB |
| nsmithy | NSmithy.Http.dll | 0.23.0.0 | 58 KB |
| nsmithy | NSmithy.Protocols.AwsJson.dll | 0.23.0.0 | 18 KB |
| **nsmithy** | **total** | | **2,018 KB** |

AWS SDK / NSmithy total size: 1.18x.

## Environment

```
OS:       macOS 26.5.1 (Arm64)
CPU:      Apple M5 Max, 18 logical cores
Runtime:  .NET 10.0.15 (probes run on the shared runtime, default settings)
Date:     2026-12-05 16:14 UTC
```
