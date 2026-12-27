# ZenValidation 0.1.1 benchmarks on .NET 10 and .NET 11

ZenValidation 0.1.1 ships separate assemblies for both runtimes. The benchmark app restored 0.1.0 from the signed NuGet packages and 0.1.1 from [the release candidate](https://github.com/Htkym/zenvalidation/commit/9ab100ce186be2464441cde935500d011bc3c87d5bdae84dfb6ea86db6a26a34). Both apps used the same [benchmark code](../benchmarks/ZenValidation.Benchmarks) and Zendiator 2.0.0.

## Package comparison

All 48 cases on .NET 10 and 49 cases on .NET 11 used the same managed bytes per call as 0.1.0. Valid orders and orders with one failure allocated 0 B. The table covers full validation, including every failure.

| Order and failures | .NET 10 change | .NET 11 change | B/op in both versions |
| --- | ---: | ---: | ---: |
| Flat, valid | +0.63% | -0.22% | 0 |
| Flat, 1 error | -0.25% | +0.20% | 0 |
| Flat, 3 errors | +0.43% | -0.59% | 56 |
| 3 lines, valid | -2.22% | -0.09% | 0 |
| 3 lines, 1 error | +0.69% | +0.16% | 0 |
| 3 lines, 4 errors | -0.09% | +0.44% | 72 |
| 32 lines, valid | +1.84% | +0.03% | 0 |
| 32 lines, 1 error | -0.21% | +0.15% | 0 |
| 32 lines, 4 errors | +0.83% | +0.15% | 72 |

Across the nine orders, the geometric mean of the time ratios changed by **+0.18% on .NET 10** and **+0.03% on .NET 11**. Positive values mean a longer elapsed time. The measurements varied between process launches. Small differences do not establish a speedup or a slowdown.

Including every measured case, the geometric mean changed by +0.44% on .NET 10 and −0.21% on .NET 11. The [per-launch results](measurements/0.1.1/packages.tsv) cover full results, caller-owned buffers, first failure, decision-only checks, form edits, service resolution, asynchronous rules and Zendiator requests. The [0.1.0 report](benchmarks.md#matching-full-validation) describes the inputs.

## How the package comparison ran

The host used Windows 11 x64, an Intel Core Ultra 7 258V, SDK 11.0.100, workstation GC, .NET 10.0.16 and .NET 11.0.0. Release processes used logical processors 0–3 and above-normal priority. The .NET 11 application used the `net10.0` core DLL from 0.1.0 and the `net11.0` core DLL from 0.1.1. On .NET 10 both versions supplied their `net10.0` DLLs.

Each version ran in its own process. A local driver calibrated both sides with [Measurement](../benchmarks/ZenValidation.Benchmarks/Measurement.cs), used the larger call count for both versions and ran one warmup sample. It then alternated the two versions for 32 pairs, checking the checksum and thread allocations on every sample. Timing excluded process communication.

The second launch reversed startup and measurement order. The nine order cases and every case with a change above 5% in either direction in either launch ran six additional times. The change for each case uses the median of the per-launch median ratios of 0.1.1 time to 0.1.0 time. Each launch has equal weight.

## Handwritten C# and other libraries

The [README comparison](../README.md#net-validation-benchmarks) uses a separate run of the repository’s `--paired` command with 0.1.1. It reports arithmetic means for seven implementations. The [raw .NET 10 samples](measurements/0.1.1/net10.tsv) and [raw .NET 11 samples](measurements/0.1.1/net11.tsv) include per-pair times, allocation counts and interquartile ranges. The machine was shared. Total CPU usage averaged 69% for the .NET 10 run and 63% for .NET 11. Use the package comparison above to compare releases under the same load.
