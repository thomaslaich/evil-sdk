# AWS SDK vs NSmithy, DynamoDB client, per call

Ratios are AWS SDK / NSmithy: above 1 means NSmithy is faster or allocates less.
Times are medians; the full statistics are in the BenchmarkDotNet report next to this file.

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

```
BenchmarkDotNet v0.15.8, macOS Tahoe 26.5.1 (25F80) [Darwin 25.5.0]
Apple M5 Max, 1 CPU, 18 logical and 18 physical cores
.NET SDK 10.0.404
  [Host] : .NET 10.0.15 (10.0.15, 10.0.1526.53008), Arm64 RyuJIT armv8.0-a
```
