# Set NSMITHY_LOCAL=../smithy-dotnet to use a local checkout's staged codegen
# JAR and packed packages (run `just codegen pack` there first).

local := env("NSMITHY_LOCAL", "")
build_props := if local == "" { "" } else { "-p:NSmithyVersion=0.0.0-SNAPSHOT -p:NSmithyLocalFeed=" + join(absolute_path(local), "artifacts/packages") }

default:
    @just --list

# List every AWS service model with its protocols
list:
    python3 scripts/nsaws.py list

# Regenerate checked-in services (services.txt, or the given ids)
generate *ids:
    python3 scripts/nsaws.py generate {{ ids }}

# Build the checked-in services
build:
    dotnet build EvilSdk.slnx {{ build_props }}

# Generate and compile every service (or the given ids) into .sweep/ and write reports/
sweep *ids:
    python3 scripts/nsaws.py sweep {{ ids }}

# Start LocalStack in Docker for `just smoke` (4.x is the last image that runs without a license)
localstack:
    docker run --rm -d --name localstack -p 4566:4566 localstack/localstack:4.14

# Run the generated smoke tests against LocalStack (default) or AWS, for all or the given ids
smoke target="localstack" *ids:
    dotnet run --project smoke/NSmithy.Aws.Smoke.csproj {{ build_props }} -- --target {{ target }} {{ ids }}

# Pull the latest AWS models
update-models:
    git submodule update --remote --depth 1 aws-models

# Record bench/golden/ from LocalStack (`just localstack` first); review the diff
bench-capture:
    dotnet run --project bench/Bench.Capture/Bench.Capture.csproj -c Release {{ build_props }}

# Check both DynamoDB clients send and parse the same over the captured exchanges
bench-parity:
    dotnet test bench/Bench.Parity/Bench.Parity.csproj -c Release {{ build_props }}

# Per-call time and allocations, AWS SDK vs NSmithy (refuses to run unless parity passes)
bench-micro *filter="*":
    dotnet run --project bench/Bench.Micro/Bench.Micro.csproj -c Release {{ build_props }} -- \
        --filter '{{ filter }}' --inProcess --exporters GitHub --artifacts bench/results/micro

# Cold start (new process, construct, first call) and published assembly sizes
bench-coldstart runs="30":
    dotnet publish bench/Bench.ColdStart.Aws/Bench.ColdStart.Aws.csproj -c Release {{ build_props }} -o bench/.artifacts/coldstart/aws
    dotnet publish bench/Bench.ColdStart.NSmithy/Bench.ColdStart.NSmithy.csproj -c Release {{ build_props }} -o bench/.artifacts/coldstart/nsmithy
    dotnet run --project bench/Bench.ColdStart/Bench.ColdStart.csproj -c Release {{ build_props }} -- \
        --runs {{ runs }} --aws bench/.artifacts/coldstart/aws --nsmithy bench/.artifacts/coldstart/nsmithy \
        --out bench/results/coldstart.md

# The DynamoDB comparison: parity gate, then per-call benchmarks, then cold start; writes bench/results/
bench: bench-parity bench-micro bench-coldstart
