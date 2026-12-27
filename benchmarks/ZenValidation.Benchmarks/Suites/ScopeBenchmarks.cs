using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using Microsoft.Extensions.DependencyInjection;

namespace ZenValidation.Benchmarks;

[MemoryDiagnoser]
public class ScopeBenchmarks : IDisposable
{
    private readonly CreateOrder _order = new();
    private readonly ServiceProvider _provider = new ServiceCollection()
        .AddScoped<IValidator<CreateOrder>, CreateOrderRules>().BuildServiceProvider();

    [Benchmark(Baseline = true)]
    public int Shared() => CreateOrderRules.Validate(_order).Count;

    [Benchmark]
    public int Scoped()
    {
        using var scope = _provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IValidator<CreateOrder>>().Validate(_order).Count;
    }

    [GlobalCleanup]
    public void Dispose() => _provider.Dispose();
}

[SimpleJob(RunStrategy.ColdStart, launchCount: 8, warmupCount: 0, iterationCount: 1, invocationCount: 1)]
public class ColdStartBenchmarks
{
    [Benchmark]
    public int BuildResolveAndValidate()
    {
        using var provider = new ServiceCollection().AddSingleton<IValidator<CreateOrder>, CreateOrderRules>().BuildServiceProvider();
        return provider.GetRequiredService<IValidator<CreateOrder>>().Validate(new CreateOrder { Quantity = 0 }).Count;
    }
}
