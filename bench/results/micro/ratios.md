# AWS SDK vs NSmithy, DynamoDB client, per call

Ratios are AWS SDK / NSmithy: above 1 means NSmithy is faster or allocates less.
Times are medians; the full statistics are in the BenchmarkDotNet report next to this file.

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

```
BenchmarkDotNet v0.15.8, macOS Tahoe 26.5.1 (25F80) [Darwin 25.5.0]
Apple M5 Max, 1 CPU, 18 logical and 18 physical cores
.NET SDK 10.0.404
  [Host] : .NET 10.0.15 (10.0.15, 10.0.1526.53008), Arm64 RyuJIT armv8.0-a
```
