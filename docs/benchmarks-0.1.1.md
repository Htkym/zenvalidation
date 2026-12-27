# ZenValidation 0.1.1 benchmarks on .NET 10 and .NET 11

ZenValidation 0.1.1 ships separate assemblies for both runtimes. The benchmark app restored 0.1.0 from the signed NuGet packages and 0.1.1 from [the release candidate](https://github.com/Htkym/zenvalidation/commit/175842d2a2e69b06459a6252e715a9940e4d4b0835c235219c6ee45825c1e4ab). Both versions used the same [benchmark code](../benchmarks/ZenValidation.Benchmarks) and Zendiator 2.0.0.

## Package comparison

All 48 cases on .NET 10 and 49 cases on .NET 11 used the same managed bytes per call as 0.1.0. Valid orders and orders with one failure allocated 0 B. The table covers full validation, including every failure.

| Order and failures | .NET 10 change | .NET 11 change | B/op in both versions |
| --- | ---: | ---: | ---: |
| Flat, valid | -17.63% | -11.79% | 0 |
| Flat, 1 error | -14.34% | -11.03% | 0 |
| Flat, 3 errors | -1.31% | -0.08% | 56 |
| 3 lines, valid | -21.40% | -16.33% | 0 |
| 3 lines, 1 error | -18.67% | -16.20% | 0 |
| 3 lines, 4 errors | -10.40% | -10.42% | 72 |
| 32 lines, valid | -10.00% | -9.45% | 0 |
| 32 lines, 1 error | -7.30% | -8.39% | 0 |
| 32 lines, 4 errors | -7.02% | -7.86% | 72 |

For these nine full-validation cases, the geometric mean of elapsed time fell by **12.22% on .NET 10** and **10.29% on .NET 11**. The results varied between processes. In particular, the 0.08% difference for three errors on .NET 11 is too small to establish a speedup.

Across all 97 cases (18,304 pairs), the geometric mean of elapsed time fell by 8.09% on .NET 10 and 7.51% on .NET 11. The [per-launch results](measurements/0.1.1/packages.tsv) cover full results, caller-owned buffers, first failure, decision-only checks, form edits, service resolution, asynchronous rules and Zendiator requests. The [0.1.0 report](benchmarks.md#matching-full-validation) describes the inputs.

Validating all 20 fields through `ValidationSession<T>` took 14.60% less time on .NET 10 and 45.86% less on .NET 11. Editing the start date rechecked the start and end dates. That operation took 6.24% and 6.31% less time respectively, including the session update. Both operations allocated 0 B. The session now stores one generation for the whole form and checks per-field generations when work finishes out of order.

The wider comparison includes 14 small increases, from 0.05% to 1.16%. The largest was `ValidateFirst` for 32 lines with four errors on .NET 10. The comparison used the public Zendiator 2.0.0 package, which excludes the [development-only dynamic topic benchmarks](zendiator.md#build-against-a-local-zendiator-snapshot).

## How the package comparison ran

The host used Windows 11 x64, an Intel Core Ultra 7 258V, SDK 11.0.100, workstation GC, .NET 10.0.16 and .NET 11.0.0. Release processes used logical processors 0–3 and above-normal priority. The .NET 11 application used the `net10.0` core DLL from 0.1.0 and the `net11.0` core DLL from 0.1.1. On .NET 10 both versions supplied their `net10.0` DLLs.

Each version ran in its own process. A local driver calibrated both sides with [Measurement](../benchmarks/ZenValidation.Benchmarks/Measurement.cs), used the larger call count for both versions and ran one warmup sample. It then alternated the two versions for 32 pairs, checking the checksum and thread allocations on every sample. Timing excluded process communication.

Two launches reversed startup and measurement order. The nine order cases, both validation session cases and every case with a change above 5% in either direction in either launch ran six additional times. The change for each case uses the median of the per-launch median ratios of 0.1.1 time to 0.1.0 time. Each launch has equal weight.

## Handwritten C# and other libraries

For full validation, ZenValidation had the lowest aggregate mean and median time in **108 of 108 direct comparisons**. The nine inputs ran against handwritten C# and five libraries on each runtime. ZenValidation allocated fewer bytes in 94 comparisons and tied in 14. The harness verified the decision, error count and affected paths before timing. The timed caller read the number of failures. The handwritten implementation builds a list on failure. ZenValidation can defer formatting until a caller reads a message or path.

Six fresh processes per framework ran [`--paired`](../benchmarks/ZenValidation.Benchmarks/Measurement.cs). We reversed framework order between launches and ran eight alternating pairs per process after warmup. The lead between ZenValidation and handwritten C# changed in early .NET 10 runs for the valid flat order. We chose 24 additional launches per runtime for that input before running `--paired Flat/0` and retained every sample.

Direct comparisons use 240 samples per side for that order and 48 for each other order. The [README table](../README.md#net-validation-benchmarks) pools all seven ZenValidation comparisons for each row, including the separate comparison with `ValidateTokens`. It reports arithmetic mean time and median managed bytes.

The table uses only the direct pairs with handwritten C#. Times are medians in nanoseconds, with the interquartile range in parentheses. Allocation counts are bytes per call and matched across runtimes for each implementation.

| Order and failures | .NET 10 ZenValidation | .NET 10 handwritten | .NET 11 ZenValidation | .NET 11 handwritten | B/op ZenValidation | B/op handwritten |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Flat, valid | 5.35 (1.28) | 5.65 (0.86) | 5.32 (0.82) | 5.65 (0.90) | 0 | 0 |
| Flat, 1 error | 6.18 (1.34) | 16.86 (1.88) | 5.89 (0.94) | 16.28 (4.53) | 0 | 120 |
| Flat, 3 errors | 13.97 (2.31) | 20.39 (3.56) | 14.33 (1.84) | 19.96 (2.32) | 56 | 120 |
| 3 lines, valid | 8.44 (0.86) | 10.30 (2.43) | 8.39 (0.63) | 10.51 (2.69) | 0 | 0 |
| 3 lines, 1 error | 9.44 (0.95) | 45.39 (5.72) | 9.11 (0.57) | 45.91 (5.71) | 0 | 184 |
| 3 lines, 4 errors | 16.58 (1.54) | 67.04 (11.52) | 16.90 (2.21) | 73.76 (33.51) | 72 | 240 |
| 32 lines, valid | 21.98 (2.82) | 27.85 (2.87) | 22.32 (2.77) | 31.98 (2.61) | 0 | 0 |
| 32 lines, 1 error | 27.20 (9.40) | 65.78 (11.01) | 25.60 (5.52) | 66.08 (10.36) | 0 | 184 |
| 32 lines, 4 errors | 34.46 (9.49) | 87.18 (29.19) | 30.44 (3.28) | 90.26 (13.70) | 72 | 248 |

Individual runs varied. ZenValidation had a lower mean in 912 of 936 comparisons within individual launches and a lower median in 923 of 936. These timings describe this shared machine and these inputs. The [raw .NET 10 measurements](measurements/0.1.1/net10.tsv) and [raw .NET 11 measurements](measurements/0.1.1/net11.tsv) include all timings, the median, interquartile range, minimum, maximum and managed bytes for each launch.

### Valid flat order and handwritten C#

After the first six launches, ZenValidation had the lowest mean in 107 of 108 comparisons and the lowest median in 108 of 108. This breakdown shows the close pair separately. All times are in nanoseconds. Neither implementation allocated on this input.

| Runtime | Launches | ZenValidation mean | Handwritten mean | ZenValidation median | Handwritten median |
| --- | --- | ---: | ---: | ---: | ---: |
| .NET 10 | First 6 | 6.344 | 6.121 | 5.259 | 5.583 |
| .NET 10 | Additional 24 | 6.108 | 6.238 | 5.367 | 5.681 |
| .NET 10 | All 30 | 6.155 | 6.214 | 5.351 | 5.647 |
| .NET 11 | First 6 | 5.440 | 6.212 | 5.158 | 5.703 |
| .NET 11 | Additional 24 | 5.980 | 6.172 | 5.331 | 5.652 |
| .NET 11 | All 30 | 5.872 | 6.180 | 5.320 | 5.655 |

### Decision and token APIs

`IsValid` stops at the first failure. Its results appear under `/Decision` and are excluded from the full-validation comparison. It had a lower mean and median than the handwritten boolean check in all 18 comparisons, with 0 B allocated on both sides. The closest medians were 1.849 ns and 1.854 ns for three failures on .NET 11. Treat that difference as a practical tie.

`ValidateTokens` used caller-provided storage and allocated 0 B for all nine inputs on both runtimes.
