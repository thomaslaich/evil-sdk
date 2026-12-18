# Results: AWS SDK vs NSmithy, DynamoDB client

Third run, 2026-12-18, on NSmithy 0.25.0. Method and settings are in [`../README.md`](../README.md).
Each ratio divides the AWS SDK result by the NSmithy result. Values above 1
favor NSmithy.

| | Version |
| --- | --- |
| AWS SDK | AWSSDK.DynamoDBv2 4.1.0.4, AWSSDK.Core 4.1.1.3 |
| NSmithy | 0.25.0 runtime, `services/dynamodb` as checked in at this commit |
| Golden responses | LocalStack 4.14 |

```
BenchmarkDotNet v0.15.8, macOS Tahoe 26.5.1 (25F80) [Darwin 25.5.0]
Apple M5 Max, 1 CPU, 18 logical and 18 physical cores
.NET SDK 10.0.404
  [Host] : .NET 10.0.15 (10.0.15, 10.0.1526.53008), Arm64 RyuJIT armv8.0-a
Toolchain=InProcessEmitToolchain, workstation non-concurrent GC, TieredPGO off
```

## Per call

The [median times and allocations](micro/ratios.md) measure client overhead
over a replay transport. The [BenchmarkDotNet report](micro/results/Bench.Micro.ClientBenchmarks-report-github.md)
includes means, errors and garbage collection counts. BenchmarkDotNet could
not raise process priority on this host.

| Scenario | AWS SDK | NSmithy | Time ratio | AWS SDK alloc | NSmithy alloc | Alloc ratio |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| get-item-hit | 10.52 µs | 9.62 µs | 1.09x | 19.7 KB | 19.3 KB | 1.02x |
| get-item-miss | 7.30 µs | 6.47 µs | 1.13x | 15.2 KB | 15.8 KB | 0.96x |
| put-item | 8.07 µs | 7.40 µs | 1.09x | 15.9 KB | 17.0 KB | 0.94x |
| query-1 | 10.45 µs | 9.51 µs | 1.10x | 19.9 KB | 19.6 KB | 1.02x |
| query-100 | 292.89 µs | 284.03 µs | 1.03x | 436.3 KB | 367.1 KB | 1.19x |
| query-1000 | 3.03 ms | 2.91 ms | 1.04x | 4.12 MB | 3.44 MB | 1.20x |
| batch-get-item | 81.68 µs | 78.80 µs | 1.04x | 123.1 KB | 107.9 KB | 1.14x |
| error-not-found | 104.80 µs | 15.00 µs | 6.99x | 114.1 KB | 17.6 KB | 6.50x |

- NSmithy had lower median times in all eight scenarios. The largest gap was
  the modeled `ResourceNotFoundException`, which took about seven times as
  long to surface with the AWS SDK.
- For 100 and 1,000 items, NSmithy allocated about 16% less than the AWS SDK.
  It allocated more on `get-item-miss` and `put-item`.
- On `query-1000`, NSmithy allocated 3.44 MB per call, down from 3.85 MB in
  the [0.24.0 run](https://github.com/thomaslaich/evil-sdk/tree/5aa0396b74a0f636378c4907985360d555e9ae4f/bench/results).
  The previous run recorded 121 generation 2 collections per 1,000 operations
  for NSmithy. Neither SDK recorded any in this run.

## Cold start

The [cold-start report](coldstart.md) covers 30 fresh processes per probe.
Times are medians in milliseconds with the 10th and 90th percentiles in parentheses.

| Measure | AWS SDK | NSmithy | Ratio (AWS SDK / NSmithy) |
| --- | ---: | ---: | ---: |
| Process wall time | 93.6 (92.2–96.0) | 156.6 (155.2–158.9) | 0.60x |
| Process wall time, noop | 30.8 (30.2–33.6) | 31.2 (30.4–33.4) | 0.99x |
| Wall time above noop (medians) | 62.9 | 125.5 | 0.50x |
| Construct client (in process) | 27.3 (26.8–28.1) | 100.7 (100.1–102.3) | 0.27x |
| First call (in process) | 34.2 (33.6–35.3) | 23.8 (23.4–24.4) | 1.44x |
| Construct + first call | 61.5 (60.6–63.3) | 124.6 (123.5–126.2) | 0.49x |

NSmithy's first call took 10.4 ms less than the AWS SDK's, but constructing
the client took 73.4 ms longer. The median process wall time was 1.67 times
as long for NSmithy.

## Assembly sizes

The untrimmed, framework-dependent publish totaled 2,039 KB for NSmithy
and 2,373 KB for the AWS SDK, excluding each probe's own assembly.
The generated DynamoDB assembly accounted for 1,508 KB of NSmithy's total.
