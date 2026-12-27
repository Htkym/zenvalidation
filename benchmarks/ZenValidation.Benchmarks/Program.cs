using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Running;

namespace ZenValidation.Benchmarks;

internal static class Scenarios
{
    private static void Main(string[] args)
    {
        if (args is not (["--validate-only"] or ["--allocations"] or ["--paired"] or ["--paired", _]))
        {
            BenchmarkSwitcher.FromAssembly(typeof(Scenarios).Assembly).Run(args);
            return;
        }

        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var affinity = args[0] == "--paired" ? SetAffinity() : "unchanged";
        Console.WriteLine($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture} {RuntimeInformation.OSDescription}, serverGC={GCSettings.IsServerGC}, affinity={affinity}");

        var measurements = new List<Measurement>();
        foreach (int failures in new[] { 0, 1, 3 })
            new FlatBenchmarks { Failures = failures }.Add(measurements);
        foreach (int lines in new[] { 3, 32 })
            foreach (int failures in new[] { 0, 1, 4 })
                new ComplexBenchmarks { Lines = lines, Failures = failures }.Add(measurements);
        using var form = new DifferentialFormBenchmarks();
        form.Add(measurements);
        using var scopes = new ScopeBenchmarks();
        measurements.Add(new("Scope", "Shared", scopes.Shared, 0, 0));
        measurements.Add(new("Scope", "Scoped", scopes.Scoped, 0));
        if (new ColdStartBenchmarks().BuildResolveAndValidate() != 1)
            throw new InvalidOperationException("Container validation must reject a zero quantity.");
        new AsyncBenchmarks().Add(measurements);
        using var routes = new ZendiatorEndToEndBenchmarks();
        routes.Add(measurements);
#if ZENDIATOR_21
        using var none = new TopicBenchmarks { Subscribers = 0 };
        using var one = new TopicBenchmarks { Subscribers = 1 };
        using var eight = new TopicBenchmarks { Subscribers = 8 };
        using var many = new TopicBenchmarks { Subscribers = 32 };
        foreach (var topic in new[] { none, one, eight, many })
            topic.Add(measurements);
#endif

        foreach (var item in measurements)
            item.Validate();
        Console.WriteLine($"Validated {measurements.Count} cases.");

        if (args[0] == "--allocations")
        {
            Console.WriteLine("suite\tname\tB/op\trequired B/op");
            foreach (var item in measurements)
                item.CheckAllocations();
        }
        else if (args[0] == "--paired")
        {
            if (args.Length > 1)
                measurements.RemoveAll(item => !item.Suite.StartsWith(args[1], StringComparison.OrdinalIgnoreCase));
            if (measurements.Count == 0)
                throw new ArgumentException($"No matching benchmark for '{args[1]}'.");

            foreach (var group in measurements.GroupBy(item => item.Suite))
                Measurement.Compare([.. group]);
        }
    }

    private static string SetAffinity()
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            using var process = Process.GetCurrentProcess();
            if ((process.ProcessorAffinity & 0xf) == 0xf)
                process.ProcessorAffinity = 0xf;
            return $"0x{process.ProcessorAffinity:X}";
        }
        return "unsupported";
    }

}
