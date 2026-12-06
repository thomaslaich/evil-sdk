# DynamoDB client benchmarks

A reproducible comparison of evil-sdk's generated DynamoDB client (NSmithy,
`services/dynamodb`) with the official AWS SDK for .NET (`AWSSDK.DynamoDBv2`,
pinned in `Directory.Packages.props`). The design is borrowed from smithy-dotnet's
`benchmarks/`: prove both sides do the same work first, then time them over a
stub transport that replays real responses. No sockets in the timed path.

The latest results are in [`results/`](results/README.md).

## Running

Inside `pixi shell` (or with `pixi run`):

```sh
just localstack       # only needed for bench-capture
just bench-capture    # re-record golden/ from LocalStack; review the diff
just bench-parity     # the fairness gate (xunit)
just bench-micro      # per-call time and allocations -> results/micro/
just bench-coldstart  # cold start and assembly sizes  -> results/coldstart.md
just bench            # parity, micro, cold start
```

`just bench-coldstart 100` changes the number of cold-start runs (default 30).

The projects live in their own solution, `bench/Bench.slnx`, so `just build`
does not restore or compile the AWS SDK or BenchmarkDotNet.

## Layout

| Project | What it does |
| --- | --- |
| `Bench.Core` | Golden files, the replay transport, both clients' construction, the scenarios, the parity check |
| `Bench.Capture` | Recreates and seeds a `bench` table in LocalStack, runs every scenario once with the AWS SDK, writes `golden/<scenario>.json` |
| `Bench.Parity` | xunit: the parity gate per scenario, plus checks that the equal-work settings do what they claim |
| `Bench.Micro` | BenchmarkDotNet: `ClientBenchmarks.Call` per SDK and scenario, `[MemoryDiagnoser]` |
| `Bench.ColdStart.Aws`, `Bench.ColdStart.NSmithy` | One probe app per SDK: construct the client, make one call, print the times |
| `Bench.ColdStart` | Runs the published probes as fresh processes and writes the report |

## Scenarios

The table has a string partition key `pk` and a number sort key `sk`. Every
item (about 400 bytes) has an S, an integer and a decimal N, a 32-byte B, a
BOOL, an SS of three strings, an L of two N and one S, and an M holding an S,
an N and a nested M with a BOOL and an S (`Bench.Core/Data.cs`).

| Scenario | Call | Response |
| --- | --- | --- |
| `get-item-hit` | GetItem | one item, 431 bytes |
| `get-item-miss` | GetItem, absent key | `{}` |
| `put-item` | PutItem of one item | `{}` |
| `query-1`, `query-100`, `query-1000` | Query on one partition | 1, 100 and 1000 items: 454 B, 42 KB, 426 KB |
| `batch-get-item` | BatchGetItem of 25 keys | 25 items, 10.6 KB |
| `error-not-found` | GetItem on a missing table | HTTP 400 `ResourceNotFoundException`, caught |

## Method

**Capture.** `Bench.Capture` records each scenario's exchange with LocalStack
4.14, using the AWS SDK as the reference client. A golden file keeps the
request reduced to what parity compares and the response exactly as received:
status, body bytes, `Content-Type`, `x-amz-crc32` and `x-amzn-RequestId`. The
capture refuses to write a scenario that does not meet its expectations
(`Bench.Core/Expectations.cs`): for example, `query-1000` must return 1000
`Items` with `Count` 1000 in one page, and `error-not-found` must be an HTTP 400
`ResourceNotFoundException`.

The capture only ever deletes a `bench` table it created itself, which it marks
with the tag `evil-sdk:owner=bench-capture`. If LocalStack already has a `bench`
table without that tag (another project's, on a shared or persistent instance),
the capture stops with exit code 3 and leaves it alone. LocalStack returns errors
as `application/json` where DynamoDB uses `application/x-amz-json-1.0`; both
SDKs accept either, and the capture keeps what LocalStack sent.

**Replay.** `ReplayTransport` is an `HttpMessageHandler` that reads the request
body to the end, so a client cannot skip serialization, and answers with a
new `HttpResponseMessage` over the captured bytes. Both SDKs get it the
supported way: the AWS SDK through `ClientConfig.HttpClientFactory` (a factory
that returns one `HttpClient` over the handler, with SDK-side caching and
dispose-after-use off), NSmithy through the generated client's `HttpClient`
constructor. Both resolve their endpoint from the rules for `us-east-1`, as in
production, and sign every request with SigV4.

**Parity gate.** For every scenario, `ParityGate` runs each SDK twice over the
replay transport with recording on and checks:

- the golden file meets the scenario's expectations (the same ones the capture
  applies), so a swapped or edited file cannot be measured under the wrong
  name;
- the error scenario surfaced each SDK's modeled `ResourceNotFoundException`,
  and every other scenario an output;
- each call put exactly one request on the wire (no retries, no extra calls);
- each request matches the golden request in method, path, query,
  `X-Amz-Target`, `Content-Type` media type, and the body compared as parsed
  JSON (members in any order, numbers by value). Authorization, X-Amz-Date,
  User-Agent, amz-sdk-* and header order are ignored, since SigV4 and SDK
  telemetry make them differ;
- both SDKs sent to the same host, with a SigV4 `Authorization` header;
- each SDK's parsed result, mapped field by field back to DynamoDB's JSON
  (`Bench.Core/Outputs.cs`), equals the captured response body. For the error,
  the modeled exception's type and message must match `__type` and `message`.

The second call reuses the request object from the first, which proves it is
safe for the benchmark to build requests once. `just bench-parity` runs the
gate as tests, including negative ones that feed it substituted captures.
`Bench.Micro` and the cold-start runner also run it at start-up (the runner in
the parent process, outside the timed probes) and exit with code 1 without
measuring if any scenario fails, so no numbers come from unequal work.
`Bench.Micro` exits with code 4 when a filter selects no benchmark, so an old
report cannot pass for a new run.

**Per-call benchmarks.** `ClientBenchmarks.Call` runs one prepared call: build
and sign the request, pass it through the transport, parse the response into a
new output object. The request object is built once in setup on both sides,
so input construction (which differs only in each SDK's model types) is not
timed. The error scenario includes catching the modeled exception, which is
what a caller pays. BenchmarkDotNet runs with its default job, in process.

**Cold start.** Each probe is published framework-dependent in Release and run
as a new process 30 times per SDK, interleaved, after 3 untimed runs each. The
runner times the whole process from start to exit; the probe itself times
constructing the client and its first call (a GetItem hit over the replay
transport). A `--noop` run of the same app exits before touching the SDK, which
gives the runtime start-up floor to subtract. The probes link the same
`Clients.*.cs` and `ReplayTransport.cs` as the benchmarks, but each references
only its own SDK, so its publish output lists exactly that SDK's assemblies;
those are the published sizes reported.

## Equal-work settings

Every setting that differs from an SDK's defaults, and why:

| Setting | AWS SDK | NSmithy | Why |
| --- | --- | --- | --- |
| Credentials | `BasicAWSCredentials("test", "test")` | `StaticAwsCredentialsProvider(new AwsCredentials("test", "test"))` | No credential chain lookup (environment, profile files, IMDS) on either side. Both still sign every request with SigV4. |
| Region | `RegionEndpoint = us-east-1` | `Region = "us-east-1"` | Explicit, so neither reads the environment or profile for it. Both resolve the endpoint from the rules. |
| Retries | `MaxErrorRetry = 0`, `RetryMode = Standard` | `RetryStrategy = null` (NSmithy's default, which means no retries) | The replayed responses never fail transiently; retry bookkeeping is not part of the comparison. `NeitherSdkRetries` checks that a 500 reaches the caller after one request on both. |
| Stale-connection retries | `MaxStaleConnectionRetries = 0` | — (no such budget) | The AWS SDK retries connection-reset style transport errors from a separate budget (default 10) that `MaxErrorRetry` does not cover. The replay never raises them, but the setting keeps "retries off" true on every path; `AwsSdkSendsOnceOnConnectionReset` and `NSmithySendsOnceOnConnectionReset` check one send each. |
| `x-amz-crc32` | Replayed and validated (always on; no setting turns it off) | Replayed and validated (`DisableResponseCrc32Validation` left `false`, the default) | Both SDKs check DynamoDB's `x-amz-crc32` response header against the body, as they would against DynamoDB, so the check is in the timed path on both sides. `BothSdksRejectAWrongCrc32` proves each check is real (a wrong checksum fails the call), and the parity gate replays the captured, valid checksum for every scenario. |
| Flexible checksums | `ResponseChecksumValidation = WHEN_REQUIRED` | — (no setting generated) | DynamoDB models no `httpChecksum`, so this is the AWS SDK default made explicit; NSmithy generates the flexible-checksum settings only for services that model the trait. |
| HTTP client | `HttpClientFactory` returning one `HttpClient` over the replay handler | `new DynamoDB20120810Client(httpClient, config)` | The supported way to supply a handler on each side. |

Everything else is left at each SDK's defaults, including the AWS SDK's
account-ID endpoint mode (it falls back to the regional endpoint because the
credentials carry no account ID, and parity checks that both hosts match) and
the user agent and invocation-ID headers each SDK adds.

## Runtime settings

`Bench.Micro` pins the same knobs as smithy-dotnet's `Bench.Micro`:
workstation, non-concurrent GC (`ServerGarbageCollection` and
`ConcurrentGarbageCollection` false) and `TieredPGO` off. Every recipe passes
`--inProcess`, so the settings in `Bench.Micro.csproj` are the ones the
measured code runs under; `Program.cs` refuses to start if they did not take.

The cold-start probes keep the .NET defaults (tiered compilation and PGO on,
concurrent workstation GC), because cold start is about what an application
gets out of the box.

## Reading results

- Ratios are AWS SDK / NSmithy: above 1 means NSmithy is faster or allocates
  less, below 1 means the AWS SDK is.
- Allocations are deterministic; trust them from any run. Check BenchmarkDotNet's
  `Error` before quoting a time difference, and compare rows within one report.
- The replay takes the network out, so these are client overheads. Against
  DynamoDB a call also spends a network round trip (typically a millisecond or
  more), which shrinks every per-call ratio here.
