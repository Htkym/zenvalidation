# ZenValidation 0.3.0 on .NET 10 and .NET 11

[Standalone results](../README.md#net-validation-benchmarks) · [.NET 10 samples](measurements/0.3.0/net10.tsv) · [.NET 11 samples](measurements/0.3.0/net11.tsv)

## Collect every error

The [order workloads](../benchmarks/ZenValidation.Benchmarks/OrderRules.cs) check a flat order, an order with three lines and one with 32 lines. Each input has zero, one or several failures. The [parity checks](../benchmarks/ZenValidation.Benchmarks/Parity.cs) compare the result and property paths before timing. A timed call consumes the error count. Building display paths or messages on demand falls outside this interval.

Across nine inputs, six peers and two runtimes, ZenValidation used less time by both mean and median in all 108 paired comparisons. It also used the fewest managed bytes in each, including ties. The separate pass/fail comparison with handwritten C# ran on the same nine inputs on both runtimes.

The README pools ZenValidation samples across the direct comparisons for each workload. Other columns use their own samples against ZenValidation. Small margins on this shared machine can vary across launches. The raw files identify each peer and include separate decision, token, session, asynchronous and integration workloads.

## Prepare errors for a response

These calls start with an existing result. They measure the cost of [building a dictionary or reading a path](../src/ZenValidation.Abstractions/ValidationPrimitives.cs), separately from running the rules. Each cell gives median nanoseconds and managed bytes per call after warmup.

| Operation | .NET 10, 0.2.0 | .NET 10, 0.3.0 | .NET 11, 0.2.0 | .NET 11, 0.3.0 |
| --- | ---: | ---: | ---: | ---: |
| Valid result | 4.69 ns / 0 B | 1.73 ns / 0 B | 6.56 ns / 0 B | 1.71 ns / 0 B |
| Only a warning and an informational message | 58.01 ns / 296 B | 28.00 ns / 0 B | 79.10 ns / 296 B | 31.68 ns / 0 B |
| One error | 96.29 ns / 528 B | 79.81 ns / 528 B | 101.62 ns / 528 B | 82.96 ns / 528 B |
| Warning followed by one error | 106.87 ns / 528 B | 88.59 ns / 528 B | 171.09 ns / 528 B | 126.13 ns / 528 B |
| Both messages with `includeWarnings: true` | 253.90 ns / 576 B | 219.11 ns / 576 B | 339.83 ns / 576 B | 320.04 ns / 576 B |
| Format two indexes | 51.93 ns / 128 B | 28.37 ns / 80 B | 61.38 ns / 128 B | 29.92 ns / 80 B |

For the first three rows the caller reads `ToDictionary().Count`. For the next two it reads the length of the message array under `Quantity`. Only the fifth includes warnings. The last reads the length of `Rows[123].Lines[45].Quantity`. The first access parses the format and caches it on the descriptor. That initial cost falls outside the timed interval. Each subsequent read allocated 80 B for the resulting string.

The [paired measurements](measurements/0.3.0/projections.tsv) compare 0.2.0 and 0.3.0 in six pairs of separate processes per runtime. We reversed the startup order on each pair, warmed each side for at least 220 ms and four batches, then alternated the order across eight timed batches. The two versions use identical call counts for each operation, calibrated on 0.2.0. We checked the returned value in each batch and took the median of the six process medians.

## Validate Zendiator 2.2.0 requests and dynamic topics

The following cells give median nanoseconds per call and the interquartile range in parentheses for 48 measurements. The [adapter workloads](../benchmarks/ZenValidation.Benchmarks/Suites/ZendiatorEndToEndBenchmarks.cs) read the returned count or checksum immediately.

| Request | .NET 10.0.16 | .NET 11.0.1 |
| --- | ---: | ---: |
| Accepted, `Validated<int>` | 2.48 (0.60) | 7.01 (0.48) |
| Rejected, `Validated<int>` | 17.64 (1.00) | 16.86 (0.67) |
| Rejected, `ValidationFailed` | — | 16.95 (1.17) |

These request and topic measurements recorded 0 B per call on the measuring thread. The accepted request returns the quantity. The rejected paths read the failure count. The reference response uses a C# 15 union on .NET 11. Retaining an error object or formatting messages can change the allocation cost.

| Subscribers | .NET 10 per subscriber | .NET 10 once | .NET 11 per subscriber | .NET 11 once |
| --- | ---: | ---: | ---: | ---: |
| 0 | 1.71 (0.09) | 10.54 (0.77) | 1.47 (0.09) | 10.65 (0.81) |
| 1 | 12.39 (0.78) | 15.56 (1.31) | 11.94 (0.95) | 16.31 (1.52) |
| 8 | 77.01 (5.54) | 27.67 (1.53) | 73.50 (7.08) | 27.35 (2.04) |
| 32 | 290.23 (21.88) | 65.08 (4.01) | 280.81 (20.78) | 62.42 (4.26) |

Each callback increments a counter. The first approach validates the order separately in each callback. The second checks it once at the publisher before delivery. With no subscribers, the callback approach skips validation entirely. For one subscriber it was faster to check inside the callback. For eight or 32, validating once at the publisher cut the total time. Choose publisher validation when an invalid message must reach no subscribers.

## Reproduce

The measurement source was `739cdeca0fcf0f7344cfd63dc13f33062d81c9557b9d6c8cba9c93d515216c8f` before the 0.3.0 guide update. The [runner](../benchmarks/ZenValidation.Benchmarks/Program.cs) uses workstation GC and the default JIT. On Windows it used logical CPUs 0–3 with above-normal process priority, SDK 11.0.100, .NET 10.0.16 and .NET 11.0.1. The host ran other work during measurement.

```powershell
$project = 'benchmarks/ZenValidation.Benchmarks'
dotnet build "$project/ZenValidation.Benchmarks.csproj" -c Release
foreach ($tfm in 'net10.0', 'net11.0') {
    $app = "$project/bin/Release/$tfm/ZenValidation.Benchmarks.dll"
    dotnet $app --allocations
    dotnet $app --paired
    dotnet $app --paired Flat/0
}
```

Check the runtime in the first output line. For the published sample counts, run the full comparison six times per runtime, then run `--paired Flat/0` another 24 times for the valid flat case. Alternate the framework order between launches. Each [measurement](../benchmarks/ZenValidation.Benchmarks/Measurement.cs) calibrates separately, checks the expected output and records managed bytes on the calling thread.

[Earlier standalone measurements](benchmarks-0.1.1.md) · [Earlier integrations](benchmarks-0.2.0.md)
