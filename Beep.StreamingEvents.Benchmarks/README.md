# Beep.StreamingEvents Benchmarks

This project contains repeatable BenchmarkDotNet harnesses for comparing the built-in storage providers.

## Covered Scenarios

- `StorageAppendBenchmarks`
  - `AppendSingleMessageAsync`
  - `AppendBatchOf32Async`
- `StorageReadBenchmarks`
  - `ReadFirst128Async`
  - `GetLatestOffsetAsync`
- `StorageOffsetBenchmarks`
  - `CommitConsumerOffsetAsync`
  - `GetCommittedOffsetAsync`

Each benchmark runs against both:

- `memory`
- `file`

using the same `IStreamStorageProvider` surface that the runtime uses.

## Run

From the repository root:

```powershell
dotnet run -c Release --project .\Beep.StreamingEvents.Benchmarks\Beep.StreamingEvents.Benchmarks.csproj -- --filter "*Storage*"
```

BenchmarkDotNet writes detailed reports to `BenchmarkDotNet.Artifacts/`, which is already ignored by the repository.

## Notes

- The harness uses a short BenchmarkDotNet job so comparisons finish quickly during development.
- File-provider cases create isolated temp directories per benchmark class and clean them up during teardown.