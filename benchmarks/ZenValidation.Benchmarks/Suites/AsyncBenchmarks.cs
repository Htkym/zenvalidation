using BenchmarkDotNet.Attributes;

namespace ZenValidation.Benchmarks;

public sealed class EmailLookup(bool suspend)
{
    public int Calls
    {
        get; private set;
    }

    public ValueTask<bool> IsAvailableAsync(string email, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        return suspend ? CheckAsync(email) : ValueTask.FromResult(email != "taken@example.org");
    }

    private static async ValueTask<bool> CheckAsync(string email)
    {
        await Task.Yield();
        return email != "taken@example.org";
    }
}

[ZenValidator(DefaultPropertyCascade = CascadeMode.Stop)]
public sealed partial class AsyncOrderRules(EmailLookup lookup) : Validator<CreateOrder>
{
    protected override void DefineRules(RuleBuilder<CreateOrder> rules)
    {
        rules.For(x => x.Email).NotEmpty().Email().MustAsync((model, email, ct) => lookup.IsAvailableAsync(email, ct));
    }
}

[MemoryDiagnoser]
public class AsyncBenchmarks
{
    private readonly CreateOrder _available = new();
    private readonly CreateOrder _invalid = new() { Email = "bad" };
    private readonly CreateOrder _taken = new() { Email = "taken@example.org" };
    private readonly EmailLookup _immediate = new(false);
    private readonly EmailLookup _suspended = new(true);
    private readonly YieldContext _context = new();
    private readonly AsyncOrderRules _fast;
    private readonly AsyncOrderRules _slow;

    public AsyncBenchmarks()
    {
        _fast = new(_immediate);
        _slow = new(_suspended);
    }

    [GlobalSetup]
    public void Setup()
    {
        int fast = _immediate.Calls;
        int slow = _suspended.Calls;
        if (Rejected() != 1 || _immediate.Calls != fast)
            throw new InvalidOperationException("A malformed email must skip the lookup.");
        if (Completed() != 1 || _immediate.Calls != fast + 1)
            throw new InvalidOperationException("Expected one synchronously completed lookup.");
        if (Available() != 0 || _immediate.Calls != fast + 2)
            throw new InvalidOperationException("Expected a successful lookup.");
        if (YieldOnCurrentThread() != 1 || _suspended.Calls != slow + 1)
            throw new InvalidOperationException("Expected one suspended lookup.");
    }

    [Benchmark]
    public int Rejected() => GetCompleted(_fast.ValidateAsync(_invalid));

    [Benchmark]
    public int Available() => GetCompleted(_fast.ValidateAsync(_available));

    [Benchmark(Baseline = true)]
    public int Completed() => GetCompleted(_fast.ValidateAsync(_taken));

    [Benchmark]
    public ValueTask<ValidationResult> Yield() => _slow.ValidateAsync(_taken);

    private int YieldOnCurrentThread()
    {
        var previous = SynchronizationContext.Current;
        ValueTask<ValidationResult> pending;
        try
        {
            SynchronizationContext.SetSynchronizationContext(_context);
            pending = Yield();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        if (pending.IsCompleted)
            throw new InvalidOperationException("Task.Yield did not suspend validation.");
        _context.Resume();
        return GetCompleted(pending);
    }

    private static int GetCompleted(ValueTask<ValidationResult> pending)
    {
        if (!pending.IsCompleted)
            throw new InvalidOperationException("Unexpected asynchronous continuation.");
        var result = pending.Result;
        if (result.IsValid)
            return 0;
        return result.Count == 1 && result[0].PropertyName == nameof(CreateOrder.Email) ? 1 : -1;
    }

    internal void Add(List<Measurement> list)
    {
        Setup();
        list.AddRange([
            new("Async/Precheck", "Rejected", Rejected, 1, 0),
            new("Async/Success", "Available", Available, 0, 0),
            new("Async", "Completed", Completed, 1, 0),
            new("Async", "YieldOnCurrentThread", YieldOnCurrentThread, 1)
        ]);
    }

    private sealed class YieldContext : SynchronizationContext
    {
        private SendOrPostCallback? _continuation;
        private object? _state;

        public override void Post(SendOrPostCallback callback, object? state)
        {
            if (_continuation is not null)
                throw new InvalidOperationException("Expected one outstanding lookup.");
            _continuation = callback;
            _state = state;
        }

        public void Resume()
        {
            while (_continuation is { } callback)
            {
                var state = _state;
                _continuation = null;
                _state = null;
                callback(state);
            }
        }
    }
}
