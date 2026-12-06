# AWS SDK vs NSmithy, DynamoDB client, per call

Ratios are AWS SDK / NSmithy: above 1 means NSmithy is faster or allocates less.
Times are medians; the full statistics are in the BenchmarkDotNet report next to this file.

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

```
BenchmarkDotNet v0.15.8, macOS Tahoe 26.5.1 (25F80) [Darwin 25.5.0]
Apple M5 Max, 1 CPU, 18 logical and 18 physical cores
.NET SDK 10.0.404
  [Host] : .NET 10.0.15 (10.0.15, 10.0.1526.53008), Arm64 RyuJIT armv8.0-a
```
