using System.Runtime.CompilerServices;
using global::Zendiator;

namespace ZenValidation.Zendiator.Tests;

[ValidateInline(FailFast = true, RuleSet = "write")]
public readonly record struct InlineRequest(int Number) : ISyncRequest<Validated<int>>
{
    [Handler]
    public static Validated<int> Handle(InlineRequest request, Calls calls) => new(calls.Handle(request.Number));
}

[ValidateOrThrow]
public sealed record VoidRequest(int Number) : ISyncRequest
{
    [Handler]
    public static void Handle(VoidRequest request, Calls calls) => calls.Handle(request.Number);
}

[ValidateAsyncOrThrow(FailFast = true, RuleSet = "async")]
public sealed record AsyncRequest(int Number) : IRequest<int>
{
    [Handler]
    public static ValueTask<int> HandleAsync(AsyncRequest request, Calls calls) => new(calls.Handle(request.Number));
}

[ValidateOrThrow]
public readonly record struct Lookup(int Number) : ISyncMultiRequest<int>;

[ValidateAsyncOrThrow]
public sealed record ParallelLookup(int Number) : IMultiRequest<int>;

[ValidateOrThrow]
public sealed record Notice(int Number) : INotification;

[Handler]
public sealed class First(Calls calls) : ISyncRequestHandler<Lookup, int>, IRequestHandler<ParallelLookup, int>, ISyncNotificationHandler<Notice>
{
    public int Handle(Lookup request, CancellationToken cancellationToken) => calls.Handle(request.Number);
    public ValueTask<int> HandleAsync(ParallelLookup request, CancellationToken cancellationToken) => new(calls.Handle(request.Number));
    public void Handle(in Notice notification, CancellationToken cancellationToken) => calls.Handle(notification.Number);
}

[Handler]
public sealed class Second(Calls calls) : ISyncRequestHandler<Lookup, int>, IRequestHandler<ParallelLookup, int>, ISyncNotificationHandler<Notice>
{
    public int Handle(Lookup request, CancellationToken cancellationToken) => calls.Handle(request.Number + 1);
    public ValueTask<int> HandleAsync(ParallelLookup request, CancellationToken cancellationToken) => new(calls.Handle(request.Number + 1));
    public void Handle(in Notice notification, CancellationToken cancellationToken) => calls.Handle(notification.Number);
}

[ValidateAsyncOrThrow]
public sealed record Rows(int Number) : IStreamRequest<int>;

[Handler]
public sealed class StreamHandler(Calls calls) : IStreamHandler<Rows, int>
{
    public IAsyncEnumerable<int> Handle(Rows request, CancellationToken cancellationToken) =>
        Produce(calls.Handle(request.Number), cancellationToken);

    private static async IAsyncEnumerable<int> Produce(int value, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield return value;
    }
}

#if NET11_0_OR_GREATER
public sealed record Accepted(int Number);
public union Receipt(Accepted, ValidationFailed);

#if ZENDIATOR_21
[MapPost("/orders")]
#endif
[Validate]
public sealed record Save(int Number) : ISyncRequest<Receipt>, IValidated
{
    [Handler]
    public static Receipt Handle(Save request, Calls calls) => new Accepted(calls.Handle(request.Number));
}

[ValidateAsync]
public sealed record SaveAsync(int Number) : IRequest<Receipt>
{
    [Handler]
    public static ValueTask<Receipt> HandleAsync(SaveAsync request, Calls calls) =>
        new(new Receipt(new Accepted(calls.Handle(request.Number))));
}

#if ZENDIATOR_21
public sealed record AutoSave(int Number) : ISyncRequest<Receipt>, IValidated
{
    [Handler]
    public static Receipt Handle(AutoSave request, Calls calls) => new Accepted(calls.Handle(request.Number));
}
#endif
#endif

#if ZENDIATOR_21
public sealed record AutoGuard(int Number) : ISyncRequest<int>, IValidatedOrThrow
{
    [Handler]
    public static int Handle(AutoGuard request, Calls calls) => calls.Handle(request.Number);
}

public sealed record Enqueue(int Number) : ISyncRequest<Cascaded<int, VoidRequest>>
{
    [Handler]
    public static Cascaded<int, VoidRequest> Handle(Enqueue request) => new(42, new VoidRequest(request.Number));
}

public sealed record Dynamic(int Number) : INotification;
#endif

public sealed class BatchRoutes;

public static class Other
{
    public sealed class Mediator
    {
        public int SendAll(in Lookup request, CancellationToken token) => -request.Number;
        public ValueTask<int> SendAllAsync(ParallelLookup request, CancellationToken token) => new(-request.Number);
    }
}

public readonly record struct OtherLookup(int Number) : ISyncMultiRequest<int>
{
    public static implicit operator Lookup(OtherLookup message) => new(message.Number);

    [Handler]
    public static int Handle(OtherLookup request) => -request.Number;
}
