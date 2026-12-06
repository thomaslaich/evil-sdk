# Results: AWS SDK vs NSmithy, DynamoDB client

Second run, 2026-12-06, on NSmithy 0.24.0. Method and settings are in [`../README.md`](../README.md).
Every ratio is AWS SDK / NSmithy: above 1 means NSmithy is faster or smaller,
below 1 means the AWS SDK is.

| | Version |
| --- | --- |
| AWS SDK | AWSSDK.DynamoDBv2 4.1.0.4, AWSSDK.Core 4.1.1.3 |
| NSmithy | 0.24.0 runtime, `services/dynamodb` as checked in at this commit |
| Golden responses | LocalStack 4.14 |

```
BenchmarkDotNet v0.15.8, macOS Tahoe 26.5.1 (25F80) [Darwin 25.5.0]
Apple M5 Max, 1 CPU, 18 logical and 18 physical cores
.NET SDK 10.0.404
  [Host] : .NET 10.0.15 (10.0.15, 10.0.1526.53008), Arm64 RyuJIT armv8.0-a
Toolchain=InProcessEmitToolchain, workstation non-concurrent GC, TieredPGO off
```

## Per call

From [`micro/ratios.md`](micro/ratios.md); the full BenchmarkDotNet report,
with error and GC columns, is
[`micro/results/Bench.Micro.ClientBenchmarks-report-github.md`](micro/results/Bench.Micro.ClientBenchmarks-report-github.md).
Median times.

| Scenario | AWS SDK | NSmithy | Time ratio | AWS SDK alloc | NSmithy alloc | Alloc ratio |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| get-item-hit | 10.81 µs | 9.80 µs | 1.10x | 19.7 KB | 19.6 KB | 1.01x |
| get-item-miss | 7.32 µs | 6.71 µs | 1.09x | 15.2 KB | 15.6 KB | 0.97x |
| put-item | 8.34 µs | 7.64 µs | 1.09x | 15.9 KB | 16.8 KB | 0.95x |
| query-1 | 10.97 µs | 9.91 µs | 1.11x | 19.9 KB | 19.8 KB | 1.00x |
| query-100 | 317.36 µs | 297.35 µs | 1.07x | 436.3 KB | 408.3 KB | 1.07x |
| query-1000 | 3.43 ms | 3.42 ms | 1.00x | 4.12 MB | 3.85 MB | 1.07x |
| batch-get-item | 86.63 µs | 82.29 µs | 1.05x | 123.1 KB | 118.1 KB | 1.04x |
| error-not-found | 108.51 µs | 16.56 µs | 6.55x | 115.0 KB | 18.8 KB | 6.11x |

- Small calls (one item or none): NSmithy is about 9–11 % faster and
  allocates about the same; on `get-item-miss` and `put-item` it allocates
  3–5 % more.
- Large responses: NSmithy allocates about 7 % less at 100 and 1000 items. At
  1000 items the two are level on time. NSmithy still shows 121 gen-2
  collections per 1000 operations against none for the AWS SDK; why is not
  yet investigated.
- `batch-get-item`: NSmithy is 5 % faster; in the first run it was within
  noise (StdDev 19.5 µs, now 0.4 µs).
- Modeled error: the AWS SDK takes 6.6x the time and 6.1x the allocations to
  surface `ResourceNotFoundException`.

### Changes since the first run (NSmithy 0.23.0)

NSmithy 0.24.0 validates DynamoDB's `x-amz-crc32` response header, so the
replay now sends it and both SDKs check the body against it in the timed path.
In the first run the header was left out, which meant neither SDK checksummed
the response. Both sides therefore do more work per call than before, roughly
in proportion to the body size: the AWS SDK's `query-1000` went from 2.84 ms
to 3.43 ms and NSmithy's from 3.21 ms to 3.42 ms. The first run's numbers are
in this file's git history.

## Cold start

From [`coldstart.md`](coldstart.md): 30 fresh processes per SDK, median
milliseconds (p10–p90).

| Measure | AWS SDK | NSmithy | Ratio |
| --- | ---: | ---: | ---: |
| Process wall time | 91.8 (90.9–93.1) | 160.0 (158.3–162.8) | 0.57x |
| Process wall time, noop | 29.8 | 30.3 | 0.98x |
| Construct client | 26.7 | 101.4 | 0.26x |
| First call | 34.2 | 27.8 | 1.23x |
| Construct + first call | 60.9 | 129.0 | 0.47x |

NSmithy's first call is faster, but constructing its client costs 101 ms
against 27 ms, so a new process takes 1.7x as long to its first result. Construction
is about 6 ms faster than on 0.23.0 (0.24.0 stopped embedding endpoint rules
in the runtime schemas, which may account for it), but most of the gap
remains. Not yet profiled. The generated
constructor builds all 58 operation bindings up front, so eager construction
and the JIT of the generated code are the likely cause.

## Assembly sizes

Framework-dependent publish, not trimmed: AWS SDK 2,373 KB (AWSSDK.Core,
AWSSDK.DynamoDBv2, AWSSDK.Extensions.Numerics, System.IO.Hashing) against
NSmithy 2,044 KB (the generated NSmithy.Aws.Dynamodb at 1,520 KB plus six
runtime assemblies and, new in 0.24.0 for the checksums, System.IO.Hashing),
1.16x.
