using System.ComponentModel;

namespace ZenValidation.Zendiator;

[EditorBrowsable(EditorBrowsableState.Never)]
public static class MultiValidation<TRequest>
{
    [ThreadStatic]
    private static Batch s_current;
    private static AsyncLocal<AsyncBatch?>? s_pending;
    private static readonly object First = new();

    public static Batch Enter(in TRequest request)
    {
        var previous = s_current;
        s_current = new(request);
        return previous;
    }

    public static IDisposable EnterAsync(TRequest request)
    {
        var slot = LazyInitializer.EnsureInitialized(ref s_pending);
        return slot.Value = new AsyncBatch(slot, request);
    }

    internal static bool IsRepeat(in TRequest request, object settings)
    {
        if (s_current.IsActive)
            return s_current.IsRepeat(in request, settings);
        return s_pending?.Value is { } batch && batch.Current.IsRepeat(in request, settings);
    }

    internal static void Complete(in TRequest request, object settings, bool success)
    {
        if (s_current.IsActive)
            s_current.Complete(in request, settings, success);
        else if (s_pending?.Value is { } batch)
            batch.Current.Complete(in request, settings, success);
    }

    public struct Batch : IDisposable
    {
        private readonly TRequest _request;
        private object? _settings;
        private int _depth;

        internal Batch(in TRequest request) => (_request, _settings) = (request, First);

        internal readonly bool IsActive => _settings is not null;

        private readonly bool Matches(in TRequest request) => IsActive && (typeof(TRequest).IsValueType
            ? EqualityComparer<TRequest>.Default.Equals(_request, request)
            : ReferenceEquals(_request, request));

        internal bool IsRepeat(in TRequest request, object settings) =>
            Matches(in request) && _depth++ == 0 && ReferenceEquals(_settings, settings);

        internal void Complete(in TRequest request, object settings, bool success)
        {
            if (Matches(in request) && _depth > 0 && --_depth == 0)
                _settings = success ? settings : First;
        }

        public readonly void Dispose() => s_current = this;
    }

    private sealed class AsyncBatch(AsyncLocal<AsyncBatch?> slot, TRequest request) : IDisposable
    {
        private readonly AsyncBatch? _parent = slot.Value;

        internal Batch Current = new(in request);

        public void Dispose()
        {
            Current = default;
            slot.Value = _parent;
        }
    }
}
