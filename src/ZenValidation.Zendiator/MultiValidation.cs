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

    public struct Batch : IDisposable
    {
        private readonly TRequest _request;
        private object? _settings;

        internal Batch(in TRequest request) => (_request, _settings) = (request, First);

        internal readonly bool IsActive => _settings is not null;

        internal bool IsRepeat(in TRequest request, object settings)
        {
            if (!IsActive || !(typeof(TRequest).IsValueType
                ? EqualityComparer<TRequest>.Default.Equals(_request, request)
                : ReferenceEquals(_request, request)))
                return false;
            if (ReferenceEquals(_settings, First))
            {
                _settings = settings;
                return false;
            }

            return ReferenceEquals(_settings, settings);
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
