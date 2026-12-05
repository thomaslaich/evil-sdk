# Results: AWS SDK vs NSmithy, DynamoDB client

First run, 2026-12-05. Method and settings are in [`../README.md`](../README.md).
Every ratio is AWS SDK / NSmithy: above 1 means NSmithy is faster or smaller,
below 1 means the AWS SDK is.

| | Version |
| --- | --- |
| AWS SDK | AWSSDK.DynamoDBv2 4.1.0.4, AWSSDK.Core 4.1.1.3 |
| NSmithy | 0.23.0 runtime, `services/dynamodb` as checked in at this commit |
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
| get-item-hit | 10.59 µs | 9.32 µs | 1.14x | 19.6 KB | 19.5 KB | 1.01x |
| get-item-miss | 7.08 µs | 6.13 µs | 1.15x | 15.1 KB | 15.6 KB | 0.97x |
| put-item | 7.97 µs | 7.09 µs | 1.12x | 15.8 KB | 16.7 KB | 0.95x |
| query-1 | 10.26 µs | 8.99 µs | 1.14x | 19.8 KB | 19.7 KB | 1.00x |
| query-100 | 287.21 µs | 267.34 µs | 1.07x | 436.2 KB | 408.2 KB | 1.07x |
| query-1000 | 2.84 ms | 3.21 ms | 0.88x | 4.12 MB | 3.85 MB | 1.07x |
| batch-get-item | 93.78 µs | 97.21 µs | 0.96x | 123.0 KB | 118.0 KB | 1.04x |
| error-not-found | 108.79 µs | 16.26 µs | 6.69x | 114.9 KB | 18.8 KB | 6.12x |

- Small calls (one item or none): NSmithy is about 12–15 % faster and
  allocates about the same; on `get-item-miss` and `put-item` it allocates
  3–5 % more.
- Large responses: NSmithy allocates about 7 % less at 100 and 1000 items. At
  1000 items it is 12 % slower. The visible difference in the report is GC:
  121 gen-2 collections per 1000 operations for NSmithy against none for the
  AWS SDK. Why is not yet investigated.
  `batch-get-item` is within noise (NSmithy's StdDev there is 19.5 µs).
- Modeled error: the AWS SDK takes 6.7x the time and 6.1x the allocations to
  surface `ResourceNotFoundException`.

## Cold start

From [`coldstart.md`](coldstart.md): 30 fresh processes per SDK, median
milliseconds (p10–p90).

| Measure | AWS SDK | NSmithy | Ratio |
| --- | ---: | ---: | ---: |
| Process wall time | 86.8 (86.3–88.3) | 162.0 (161.3–163.4) | 0.54x |
| Process wall time, noop | 28.5 | 28.7 | 0.99x |
| Construct client | 25.5 | 107.7 | 0.24x |
| First call | 31.9 | 24.7 | 1.29x |
| Construct + first call | 57.4 | 132.3 | 0.43x |

NSmithy's first call is faster, but constructing its client costs 108 ms
against 26 ms, so a new process takes 1.9x as long to its first result. Not yet
profiled. The generated constructor builds all 58 operation bindings up front
and the service schema is about 11 000 lines of generated code, so eager
construction and the JIT of that code are the likely cause.

## Assembly sizes

Framework-dependent publish, not trimmed: AWS SDK 2,373 KB (AWSSDK.Core,
AWSSDK.DynamoDBv2, AWSSDK.Extensions.Numerics, System.IO.Hashing) against
NSmithy 2,018 KB (the generated NSmithy.Aws.Dynamodb at 1,573 KB plus six
runtime assemblies), 1.18x.
