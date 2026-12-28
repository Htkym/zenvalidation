# ZenValidation 0.2.0 with Zendiator 2.1.0

This report covers [request validation](zendiator.md) and [dynamic topics](pubsub.md) on .NET 10 and .NET 11.
The [0.1.1 core report](benchmarks-0.1.1.md) compares standalone validation with handwritten C# and five libraries.

The tables show median nanoseconds per call, with the interquartile range in parentheses.
Every timed sample in the [raw results](measurements/0.2.0/zendiator.tsv) recorded 0 B of managed allocation per call on the measuring thread.

## Request validation with Send

| Request | .NET 10 | .NET 11 |
| --- | ---: | ---: |
| Accepted, `Validated<int>` | 2.73 (0.59) | 7.34 (0.22) |
| Rejected, `Validated<int>` | 18.45 (0.98) | 17.43 (5.08) |
| Rejected, C# 15 response union | — | 17.19 (1.28) |

The request carries one integer. The handler returns the quantity on success.
On failure the caller reads the error count immediately. The reference case uses `ValidationFailed.Result` on .NET 11.
Retaining that object or reading its `Errors` dictionary can allocate.

## Synchronous topic delivery

The message is an order with three lines. Each subscriber increments a counter.
**Per subscriber** runs the validator inside every callback. **Once** calls `TryPublish` at the publisher before any callback.

| Subscribers | .NET 10 per subscriber | .NET 10 once | .NET 11 per subscriber | .NET 11 once |
| --- | ---: | ---: | ---: | ---: |
| 0 | 1.71 (0.18) | 10.77 (0.43) | 1.46 (0.12) | 10.89 (0.44) |
| 1 | 12.39 (0.98) | 15.93 (0.64) | 11.79 (0.51) | 16.34 (1.03) |
| 8 | 74.09 (5.53) | 27.05 (1.37) | 72.87 (5.22) | 27.78 (6.99) |
| 32 | 286.36 (20.92) | 62.58 (3.63) | 273.59 (20.41) | 60.81 (3.75) |

With zero subscribers, the callback version skips validation entirely. With one, the publisher check cost a few extra nanoseconds.
At eight and 32 subscribers, validating once reduced repeated work. The publisher rejects invalid input even when no listener exists.

## Reproduce the measurements

The [benchmark project](../benchmarks/ZenValidation.Benchmarks/Suites/ZendiatorEndToEndBenchmarks.cs) used Release builds, SDK 11.0.100, .NET 10.0.16 and .NET 11.0.0.
The host ran Windows 11 x64 on an Intel Core Ultra 7 258V. Processes used logical processors 0–3, above-normal priority and workstation GC.
Four launches per command and framework each collected eight samples per method after warmup.
Framework order reversed between launches. Each table cell uses all 32 samples. The interquartile range is the difference between the medians of the upper and lower halves.
The runner checks result counts and delivery counts before timing. The raw results also cover a one-rule value type and delivery without validation.

```powershell
dotnet build benchmarks/ZenValidation.Benchmarks -c Release
$out = New-Item -ItemType Directory -Force artifacts/benchmarks
$frameworks = "net10.0", "net11.0"
foreach ($launch in 1..4) {
    foreach ($tfm in $frameworks) {
        $app = "benchmarks/ZenValidation.Benchmarks/bin/Release/$tfm/ZenValidation.Benchmarks.dll"
        dotnet $app --paired Send/ > "$out/$tfm-$launch-Send.log"
        dotnet $app --paired Topic/ > "$out/$tfm-$launch-Topic.log"
    }
    [array]::Reverse($frameworks)
}
```
