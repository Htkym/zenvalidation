# .NET validation benchmarks for ZenValidation 0.1.0

For the multi-targeted release, see the [0.1.1 results on .NET 10 and .NET 11](benchmarks-0.1.1.md).

Collecting every failure stayed within the time and allocation budgets for both order models on both runtimes. The 20-field form and the inline request also met their targets. The eight-subscriber case met its 34.81 ns budget in isolated processes. The run that shared one process across workloads exceeded it on both runtimes.

ZenValidation had the lower median in all 90 direct comparisons against five validation libraries, across nine order inputs and two runtimes. Allocation was lowest or tied for lowest. The manual validator was faster on valid flat and three-line inputs. Treat small margins as ties in practice. For example, on .NET 10 the paired valid flat run measured 5.28 ns for ZenValidation and 5.35 ns for ZeroAlloc.Validation. Pooling the ZenValidation samples across all peers gives 5.37 ns and reverses that ranking.

The [paired .NET 10 samples](measurements/net10.tsv) and [paired .NET 11 samples](measurements/net11.tsv) include the eight times for each comparison, calls per sample, medians, interquartile ranges, extrema and median allocations.

All measurements below use the code at `09a3b6d`, a local build of 0.1.0 from 2026-12-27. The host was an Intel Core Ultra 7 258V running Windows 11 x64, build 26300, with SDK 11.0.100, .NET 10.0.16 and 11.0.0. Both runtimes used workstation GC, Release builds and default JIT settings.

The [0.1.0 README comparison](https://github.com/Htkym/zenvalidation/blob/v0.1.0/README.md#net-validation-benchmarks) reports mean times for the same .NET 11 order samples. This report uses medians to show typical latency and the middle half of each distribution.

## Prototype targets

Each cell gives **median ns (IQR in ns) / bytes per call**. The target column gives the prototype budgets. The full-result measurements include every failure. A separate row uses a caller-owned buffer.

| Call | Target | .NET 10 | .NET 11 |
| --- | ---: | ---: | ---: |
| Flat, valid | 11.83 / 0 | 5.37 (0.36) / 0 | 5.79 (1.02) / 0 |
| Flat, one failure | 12.69 / 0 | 5.70 (0.30) / 0 | 6.11 (0.35) / 0 |
| Flat, three failures | 17.62 / 56 | 12.93 (2.77) / 56 | 15.38 (2.69) / 56 |
| Three lines, valid | 22.34 / 0 | 8.98 (0.28) / 0 | 9.48 (0.94) / 0 |
| Three lines, one failure | 24.53 / 0 | 9.43 (0.31) / 0 | 10.56 (0.37) / 0 |
| Three lines, four failures | 26.05 / 72 | 17.67 (2.60) / 72 | 17.11 (1.17) / 72 |
| Four failures into a span | 20.08 / 0 | 8.60 (0.25) / 0 | 9.55 (0.48) / 0 |
| Rejected inline request | 0 B | 24.39 (0.17) / 0 | 17.21 (0.15) / 0 |
| Edit a date, recheck two fields | 36.83 / 0 | 4.45 (0.08) / 0 | 4.34 (0.22) / 0 |
| One order, eight subscribers | 34.81 / 0 | 37.31 (1.21) / 0 | 36.88 (1.92) / 0 |

The date edit runs `GetAffectedMask` and `ValidateMask` for `StartDate` and `EndDate`. The [session results](#sessions-services-and-requests) also include committing the change. The [topic results](#dynamic-topics) show how process isolation affects the delivery time.

## Matching full validation

Each implementation receives the same model instances. The harness checks the decision, count and complete multiset of error paths against explicit expectations before timing. A second check compares first failure, boolean and token APIs to the full ZenValidation result. Each timed call consumes the count. Rendering messages, building a path for display and serializing a response are outside the loop. Libraries that do this work eagerly pay for it during validation.

- `CreateOrder` has four members and five checks. It requires a nonblank customer ID of at most 32 characters, a valid email, a positive quantity and a positive price. One failure is a zero price. Three failures are a blank ID, a malformed email and a zero quantity.
- `CheckoutOrder` adds a subtotal comparison, two postal-code checks, a nonempty array and two checks per line. That gives 15 checks for three lines and 73 for 32. The one-error case fails the last line's unit price. The four-error case also fails the ID, discount and last quantity.
- All implementations share the same email predicate. The manual implementation collects value-type failures in a list on demand. Its decision-only path short-circuits. The benchmark uses FluentValidation 12.2.0, ValiCraft 1.0.49, ZeroAlloc.Validation 3.2.0, Immediate.Validations 3.10.0 and Microsoft.Extensions.Validation 10.0.16 or 11.0.1 with DataAnnotations.

The column suffix is the number of failures. **Times are median ns / bytes per call**. `Order` uses three lines.

### .NET 10

| Implementation | Flat 0 | Flat 1 | Flat 3 | Order 0 | Order 1 | Order 4 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| ZenValidation | 5.37 / 0 | 5.70 / 0 | 12.93 / 56 | 8.98 / 0 | 9.43 / 0 | 17.67 / 72 |
| Handwritten | 4.92 / 0 | 16.78 / 120 | 21.00 / 120 | 7.74 / 0 | 36.37 / 184 | 59.99 / 240 |
| FluentValidation | 134.92 / 680 | 683.91 / 2952 | 1637.22 / 5360 | 1053.22 / 3608 | 1761.39 / 5880 | 4018.10 / 11008 |
| ValiCraft | 6.26 / 0 | 44.10 / 272 | 79.08 / 488 | 25.06 / 144 | 84.11 / 480 | 209.70 / 1272 |
| ZeroAlloc.Validation | 5.35 / 0 | 27.66 / 56 | 59.80 / 120 | 9.71 / 0 | 54.66 / 120 | 129.53 / 272 |
| Immediate.Validations | 31.09 / 240 | 550.63 / 2080 | 1187.84 / 3912 | 167.88 / 1200 | 735.11 / 3232 | 2168.33 / 7824 |
| Microsoft.Extensions.Validation | 408.62 / 952 | 555.62 / 1392 | 749.53 / 1712 | 2082.05 / 5416 | 2292.80 / 5856 | 2763.27 / 6536 |

### .NET 11

| Implementation | Flat 0 | Flat 1 | Flat 3 | Order 0 | Order 1 | Order 4 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| ZenValidation | 5.79 / 0 | 6.11 / 0 | 15.38 / 56 | 9.48 / 0 | 10.56 / 0 | 17.11 / 72 |
| Handwritten | 4.52 / 0 | 16.56 / 120 | 19.66 / 120 | 9.26 / 0 | 44.82 / 184 | 60.05 / 240 |
| FluentValidation | 123.50 / 680 | 719.75 / 2936 | 1584.34 / 5312 | 1168.90 / 3608 | 1976.47 / 5864 | 3839.93 / 10944 |
| ValiCraft | 6.37 / 0 | 53.61 / 272 | 85.56 / 488 | 25.96 / 144 | 95.82 / 480 | 199.97 / 1272 |
| ZeroAlloc.Validation | 6.00 / 0 | 29.01 / 56 | 65.34 / 120 | 9.56 / 0 | 60.62 / 120 | 138.27 / 272 |
| Immediate.Validations | 39.09 / 240 | 650.18 / 2072 | 1523.52 / 3888 | 169.08 / 1200 | 829.92 / 3224 | 2224.50 / 7792 |
| Microsoft.Extensions.Validation | 399.97 / 1216 | 551.43 / 1680 | 1054.49 / 2248 | 1769.18 / 6600 | 2187.07 / 6928 | 2594.74 / 7960 |

### Longer collections

| 32 lines | .NET 10 valid | One failure | Four failures | .NET 11 valid | One failure | Four failures |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| ZenValidation | 22.01 / 0 | 23.46 / 0 | 35.83 / 72 | 23.80 / 0 | 26.88 / 0 | 33.00 / 72 |
| Handwritten | 22.55 / 0 | 57.12 / 184 | 67.47 / 248 | 28.83 / 0 | 70.11 / 184 | 86.02 / 248 |
| FluentValidation | 7160.95 / 27912 | 8480.99 / 30184 | 11076.17 / 35312 | 7604.06 / 27912 | 10850.54 / 30168 | 12772.86 / 35248 |
| ValiCraft | 142.74 / 1536 | 221.14 / 1872 | 347.83 / 2672 | 167.58 / 1536 | 293.93 / 1872 | 374.72 / 2672 |
| ZeroAlloc.Validation | 31.30 / 0 | 80.83 / 120 | 157.20 / 280 | 35.90 / 0 | 89.15 / 120 | 139.08 / 280 |
| Immediate.Validations | 1045.78 / 8160 | 1749.52 / 10192 | 3732.03 / 14792 | 1131.24 / 8160 | 1840.51 / 10184 | 2963.89 / 14760 |
| Microsoft.Extensions.Validation | 12902.28 / 38768 | 13452.78 / 39208 | 15564.85 / 39888 | 10974.17 / 45288 | 11619.07 / 45616 | 11219.53 / 46648 |

Checking text dominates short flat inputs. Line validation also reads each array element. ZenValidation records failures in bits for bounded rule sets and uses a stack buffer with pooled overflow for larger inputs. Each result holds its first 16-byte token inline. Two or three extra tokens cost one 56- or 72-byte array on this x64 runtime. Dynamic messages and paths with more than two indices can require extra storage.

## Sessions, services and requests

Values are **median ns (IQR in ns) / bytes per call**. The two short-circuit checks use the same four-error order.

| Call | .NET 10 | .NET 11 |
| --- | ---: | ---: |
| Four failures, stop at first | 2.53 (0.02) / 0 | 2.84 (0.10) / 0 |
| Four failures, decision only | 1.49 (0.03) / 0 | 1.82 (0.15) / 0 |
| Four failures, manual decision | 1.73 (0.03) / 0 | 2.10 (0.08) / 0 |
| All 20 fields | 17.67 (0.42) / 0 | 17.49 (0.33) / 0 |
| Two fields with session commit | 30.88 (0.51) / 0 | 29.66 (0.28) / 0 |
| All 20 fields with session commit | 47.33 (1.00) / 0 | 51.15 (0.83) / 0 |
| Static validation | 5.50 (0.09) / 0 | 5.46 (0.11) / 0 |
| Create scope, resolve, validate, dispose | 74.67 (3.02) / 336 | 78.52 (2.32) / 336 |
| Reject before lookup | 3.59 (0.08) / 0 | 4.27 (0.10) / 0 |
| Completed lookup, valid | 7.50 (0.22) / 0 | 6.10 (0.11) / 0 |
| Completed lookup, rejected | 25.02 (0.19) / 0 | 20.30 (0.25) / 0 |
| Suspended lookup, rejected | 163.30 (1.63) / 112 | 130.55 (5.94) / 112 |
| Inline send, accepted | 3.55 (0.12) / 0 | 7.15 (0.05) / 0 |
| Reference union, rejected | — | 16.78 (0.35) / 0 |

The session maintains per-field generations and updates an error store. Full validation visits all 20 fields. The two-field operation was 3.97× faster on .NET 10 and 4.03× faster on .NET 11 than the full check. Including session updates, the factors were 1.53× and 1.72×. The scoped path creates and disposes an `IServiceScope` and resolves a validator. The cold-start job includes provider construction, the first resolution and the first validation in a new process.

The cold-start benchmark used eight fresh processes per runtime and one invocation in each process. Median (IQR) was 22.66 ms (2.07 ms) on .NET 10 and 19.01 ms (2.20 ms) on .NET 11. It measures the benchmark method, excluding process launch.

The asynchronous rule checks an email. Invalid syntax skips the lookup. The suspended lookup reaches `Task.Yield()` and resumes on a local synchronization context so that the per-thread allocation counter captures its continuation. The result includes the lookup state machine. BenchmarkDotNet's `AsyncBenchmarks.Yield` uses the regular scheduler.

`Send` goes through a resolved `IZendiator` and a generated handler route. The request fails before the handler runs when its count is zero. `Validated<int>` carries the token inline. The C# 15 reference-union case is available on .NET 11. Its consumer reads the count without retaining the object, so the JIT can eliminate a reference allocation. The harness enforces a ceiling of 64 B there. The inline case requires exactly 0 B.

## Dynamic topics

The Zendiator 2.1 snapshot is `97e73414e911cb1b33a1fe3973c3280ba0b07805`. Each subscriber increments a counter. Setup checks the delivery count and verifies that an invalid order reaches no subscriber. The paired run uses the same process for all topic sizes and callback types.

**Each** validates inside every callback. **Once** calls `TryPublish` before the broker reads its snapshot, including when no one is listening. **Delivery only** calls the same broker without validation. The last row uses a separate one-rule struct message. Values are **median ns / bytes per call**.

| Order validation | .NET 10 each | Once | Delivery only | .NET 11 each | Once | Delivery only |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 subscribers | 1.80 / 0 | 13.60 / 0 | 1.56 / 0 | 1.32 / 0 | 11.16 / 0 | 1.53 / 0 |
| 1 subscriber | 13.05 / 0 | 14.04 / 0 | 6.66 / 0 | 14.42 / 0 | 15.81 / 0 | 7.29 / 0 |
| 8 subscribers | 70.45 / 0 | 37.31 / 0 | 31.13 / 0 | 70.79 / 0 | 36.88 / 0 | 29.07 / 0 |
| 32 subscribers | 275.33 / 0 | 119.73 / 0 | 113.02 / 0 | 250.54 / 0 | 149.40 / 0 | 159.38 / 0 |
| 8 subscribers, quantity only | 74.89 / 0 | 26.47 / 0 | — | 69.01 / 0 | 27.73 / 0 | — |

For a second measurement, BenchmarkDotNet ran each method in a separate process, with two launches per method, five warmup intervals and ten measured intervals per launch. Each interval targeted 300 ms. All 20 observations per method are included. The [isolated samples](measurements/isolated.tsv) also include the cold-start job. Values below are **median ns (IQR in ns) / bytes per call** for eight subscribers.

| Method | .NET 10 | .NET 11 |
| --- | ---: | ---: |
| DeliveryOnly | 16.55 (1.03) / 0 | 16.01 (0.89) / 0 |
| PerSubscriber | 72.26 (6.00) / 0 | 66.49 (7.03) / 0 |
| Once | 27.53 (1.31) / 0 | 24.74 (3.84) / 0 |

The isolated and mixed runs share a model, an actual broker and the same callbacks. The process histories, timing loops, warmup and runtime profiles differ. Delivery-only timings are independent measurements. At 32 subscribers on .NET 11 that time exceeded the one-check time, so subtracting the rows would give a misleading estimate of validation cost.

A third run alternated the methods across [eight pairs of fresh processes](measurements/topics.tsv) per runtime. Each process measured one method. The order reversed after each pair. Each cell gives **median ns (IQR in ns)** across eight process medians. The timing harness checked five intervals per process after five warmup intervals. Both methods used 0 B per call in every process.

| Runtime | Per subscriber | Once | Speedup |
| --- | ---: | ---: | ---: |
| .NET 10 | 76.87 (11.92) | 25.34 (3.02) | 3.03× |
| .NET 11 | 74.22 (4.53) | 26.11 (2.26) | 2.84× |

BenchmarkDotNet flagged two peaks in the .NET 11 distributions for both validation methods and in .NET 10 delivery without validation. Its cold-start interval warning is expected for one invocation per process. These measurements use all samples. The two-launch and cold-start measurements use inclusive quartiles.

Validation and dispatch both contribute to the elapsed time. The broker traverses its live subscription snapshot and calls each callback. The repeated-check baseline does no work when there are no subscribers. With one subscriber, doing the check at the boundary provides little opportunity to save time. The two approaches have different rejection behavior at zero subscribers. With eight subscribers the mixed run improved by 1.89× on .NET 10 and 1.92× on .NET 11. The prototype reported a 197.44 ns baseline for per-subscriber validation, compared with about 70 ns here. None of these runs reproduced its 5.67× ratio.

## Method

The [runner](../benchmarks/ZenValidation.Benchmarks/Measurement.cs) warms each method for at least 500 ms. It adapts the call count for roughly 12 ms per sample, with a cap of 2,097,152 calls. It runs eight A/B pairs, reversing the order every other pair. Single-method cases have eight samples. Every batch checks the return-value checksum. Allocation measurements use `GC.GetAllocatedBytesForCurrentThread()`. The separate allocation gate runs 4,096 calls per case after calibration.

For the order tables, the baseline is ZenValidation. Its median pools 56 samples across seven comparisons, including the separate token comparison. Each other implementation has eight samples. For paired runs, IQR is the median of the upper half minus the median of the lower half. Use the paired files to compare a specific pair under the same load. The paired runner used logical processors 0–3 and above-normal priority. Measurements on a shared machine can vary with CPU load, power limits and runtime optimization.

## Incremental generation

The [incremental generator test](../tests/ZenValidation.Generator.Tests/GeneratorTests.cs) measured `RunGenerators` after replacing an unrelated syntax tree. With Roslyn 4.14.0 on .NET 10 the first edit took 22.80 ms. After 6,000 warmup edits, the next 401 had a median of 0.328 ms and a middle half of 0.317–0.354 ms. The warm target is below 0.5 ms. The test checks that emission stays cached and that editing an actual dependency changes the output. This measures one validator and excludes parsing the replacement tree, project loading and IDE work.

## Reproduce

Run from the repository root. For more recent topic benchmarks, see [ZenValidation 0.2.0 with Zendiator 2.1.0](benchmarks-0.2.0.md) and [ZenValidation 0.3.0 with Zendiator 2.2.0](benchmarks-0.3.0.md). The 0.1.0 results above used the earlier development snapshot.

```powershell
dotnet build ZenValidation.slnx -c Release
foreach ($version in 10, 11) {
    $exe = "benchmarks/ZenValidation.Benchmarks/bin/Release/net$version.0/ZenValidation.Benchmarks.dll"
    dotnet $exe --validate-only
    dotnet $exe --allocations
    dotnet $exe --paired
}
```

To isolate one group, append a suite prefix such as `Complex3/4` to `--paired`. BenchmarkDotNet 0.16.0-preview.2 supports both target runtimes. Run it from the benchmark project.

```powershell
Set-Location benchmarks/ZenValidation.Benchmarks
foreach ($version in 10, 11) {
    $exe = "bin/Release/net$version.0/ZenValidation.Benchmarks.dll"
    dotnet $exe --filter '*TopicBenchmarks.Once*8*' '*TopicBenchmarks.DeliveryOnly*8*' '*TopicBenchmarks.PerSubscriber*8*' `
        --launchCount 2 --iterationCount 10 --warmupCount 5 --iterationTime 300 --outliers DontRemove --affinity 15
    dotnet $exe --filter '*ColdStartBenchmarks*'
}
```

To reproduce the isolated A/B pairs, stay in the benchmark directory. Each `dotnet` invocation starts a fresh process. `--inProcess` runs the selected method in that process. Use each invocation's median and retain the pair order.

```powershell
foreach ($version in 10, 11) {
    $exe = "bin/Release/net$version.0/ZenValidation.Benchmarks.dll"
    foreach ($pair in 1..8) {
        $methods = if ($pair % 2) { 'PerSubscriber', 'Once' } else { 'Once', 'PerSubscriber' }
        foreach ($method in $methods) {
            dotnet $exe --inProcess --filter "*TopicBenchmarks.$method*8*" --affinity 15 `
                --warmupCount 5 --iterationCount 5 --iterationTime 200 --outliers DontRemove `
                --artifacts "../../.local/topic-$version-$pair-$method"
        }
    }
}
```
