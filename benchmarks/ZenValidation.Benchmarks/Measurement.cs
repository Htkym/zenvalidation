using System.Diagnostics;

namespace ZenValidation.Benchmarks;

internal sealed record Measurement(string Suite, string Name, Func<int> Run, int Expected, int? AllocatedBytes = null, int? MaximumBytes = null)
{
    private const int Pairs = 8;

    public void Validate()
    {
        int actual = Run();
        if (actual != Expected)
            throw new InvalidOperationException($"{Suite}/{Name}: expected {Expected}, got {actual}.");
    }

    public void CheckAllocations()
    {
        Calibrate();
        var sample = Measure(4096);
        Console.WriteLine($"{Suite}\t{Name}\t{sample.Bytes:F3}\t{(MaximumBytes is int max ? "<=" + max : AllocatedBytes?.ToString())}");
    }

    public static void Compare(Measurement[] group)
    {
        var baseline = group[0];
        var referenceCount = baseline.Calibrate();
        for (int i = group.Length == 1 ? 0 : 1; i < group.Length; i++)
        {
            var candidate = group[i];
            var candidateCount = i == 0 ? referenceCount : candidate.Calibrate();
            var references = new Sample[Pairs];
            var candidates = new Sample[Pairs];

            for (int pair = 0; pair < Pairs; pair++)
            {
                if (i > 0 && pair % 2 == 0)
                    references[pair] = baseline.Measure(referenceCount);
                candidates[pair] = candidate.Measure(candidateCount);
                if (i > 0 && pair % 2 != 0)
                    references[pair] = baseline.Measure(referenceCount);
            }

            if (i > 0)
                baseline.Report(candidate.Name, referenceCount, references);
            candidate.Report(i == 0 ? "-" : baseline.Name, candidateCount, candidates);
        }
    }

    private int Calibrate()
    {
        const int maximum = 1 << 21;
        int count = 512;
        var start = Stopwatch.GetTimestamp();
        do
        {
            var sample = Measure(count, warmup: true);
            count = (int)Math.Clamp(12_000_000 / sample.Nanoseconds, 128, maximum);
        }
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 500);
        return count;
    }

    private Sample Measure(int count, bool warmup = false)
    {
        var run = Run;
        long checksum = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
            checksum += run();
        var elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        if (checksum != (long)Expected * count)
            throw new InvalidOperationException($"{Suite}/{Name}: checksum {checksum} != {Expected} * {count}.");
        if (!warmup && AllocatedBytes is int budget && bytes != (long)budget * count)
            throw new InvalidOperationException($"{Suite}/{Name}: expected {budget} B/op, got {bytes} B over {count} calls.");
        if (!warmup && MaximumBytes is int max && bytes > (long)max * count)
            throw new InvalidOperationException($"{Suite}/{Name}: expected at most {max} B/op, got {bytes} B over {count} calls.");
        return new Sample(elapsed.TotalNanoseconds / count, (double)bytes / count);
    }

    private void Report(string peer, int count, Sample[] samples)
    {
        for (int i = 0; i < samples.Length; i++)
            Console.WriteLine($"sample\t{Suite}\t{Name}\t{peer}\t{i + 1}\t{count}\t{samples[i].Nanoseconds:F4}\t{samples[i].Bytes:F4}");

        var times = samples.Select(s => s.Nanoseconds).Order().ToArray();
        var bytes = samples.Select(s => s.Bytes).Order().ToArray();
        double median = (times[3] + times[4]) / 2;
        double iqr = (times[5] + times[6] - times[1] - times[2]) / 2;
        Console.WriteLine($"summary\t{Suite}\t{Name}\t{peer}\t{median:F3}\t{iqr:F3}\t{times[0]:F3}\t{times[^1]:F3}\t{(bytes[3] + bytes[4]) / 2:F3}");
    }

    private readonly record struct Sample(double Nanoseconds, double Bytes);
}
