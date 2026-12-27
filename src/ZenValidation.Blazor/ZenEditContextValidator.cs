using System.Numerics;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using ZenValidation.Reactive;

namespace ZenValidation.Blazor;

public sealed class ZenEditContextValidator<TModel> : ComponentBase, IDisposable where TModel : class
{
    private const ushort Full = ushort.MaxValue;
    private readonly Dictionary<ushort, ValidationMessageStore> _messages = [];
    private readonly Dictionary<ushort, CancellationTokenSource> _pending = [];
    private EditContext? _context;
    private ValidationSession<TModel>? _session;
    private IValidator<TModel>? _sync;
    private IAsyncValidator<TModel>? _async;
    private ValidationMessageStore? _progress;
    private string? _ruleSet;
    private bool _includeWarnings;
    private bool _checkingOtherValidators;
    private int _formRevision;

    [CascadingParameter]
    private EditContext? CurrentEditContext
    {
        get; set;
    }

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [Parameter]
    public string? RuleSet
    {
        get; set;
    }

    [Parameter]
    public bool IncludeWarnings
    {
        get; set;
    }

    protected override void OnInitialized()
    {
        _async = Services.GetService<IAsyncValidator<TModel>>();
        if (_async is null)
            _sync = Services.GetRequiredService<IValidator<TModel>>();
    }

    protected override void OnParametersSet()
    {
        if (CurrentEditContext?.Model is not TModel)
            throw new InvalidOperationException($"Expected a cascading EditContext for {typeof(TModel)}.");

        if (CurrentEditContext != _context || RuleSet != _ruleSet)
        {
            Detach();
            _ruleSet = RuleSet;
            _context = CurrentEditContext;
            _session = _async is null ? new(_sync!) : new(_async);
            _context.OnFieldChanged += FieldChanged;
            _context.OnValidationRequested += ValidationRequested;
        }
        else if (IncludeWarnings != _includeWarnings)
        {
            ReplaceMessages(PropertyMask.All);
            _context.NotifyValidationStateChanged();
        }
        _includeWarnings = IncludeWarnings;
    }

    public Task<bool> ValidateAsync()
    {
        var context = _context ?? throw new ObjectDisposedException(GetType().Name);
        return _async is null ? ValidateFormAsync(context) : CheckAsync(null, checkForm: true);
    }

#if NET11_0_OR_GREATER
    private async Task<bool> ValidateFormAsync(EditContext context, CancellationToken cancellationToken = default)
    {
        var revision = ++_formRevision;
        return await context.ValidateAsync(cancellationToken) && revision == _formRevision;
    }
#else
    private Task<bool> ValidateFormAsync(EditContext context, CancellationToken cancellationToken = default)
    {
        var revision = ++_formRevision;
        return Task.FromResult(context.Validate() && revision == _formRevision);
    }
#endif

    private void ValidationRequested(object? sender, ValidationRequestedEventArgs args)
    {
        if (sender == _context && !_checkingOtherValidators)
            Check(null);
    }

    private void FieldChanged(object? sender, FieldChangedEventArgs args)
    {
        if (sender != _context || _context is null)
            return;

        _formRevision++;
        var field = args.FieldIdentifier;
        var resolved = _async?.TryGetPropertyToken(field.FieldName, out var token)
            ?? _sync!.TryGetPropertyToken(field.FieldName, out token);
        Check(resolved && token.Id < 128 && ReferenceEquals(field.Model, _context.Model) ? token : null);
    }

    private void Check(PropertyToken<TModel>? changed)
    {
        if (_async is not null)
        {
            CheckFromEventAsync(changed);
            return;
        }

        var model = (TModel)_context!.Model;
        if (changed is { } field)
            ReplaceMessages(_session!.ValidateFieldChanged(in model, field, _ruleSet));
        else
            ReplaceAll(_session!.ValidateAll(in model, _ruleSet));
        _context.NotifyValidationStateChanged();
    }

    private async void CheckFromEventAsync(PropertyToken<TModel>? changed)
    {
        try
        {
            var task = CheckAsync(changed);
            if (changed is null && !task.IsCompletedSuccessfully)
            {
                _progress ??= new ValidationMessageStore(_context!);
                _progress.Add(_context!.Field(string.Empty), "Validation is in progress.");
            }
            await task;
        }
        catch (Exception error)
        {
            await DispatchExceptionAsync(error);
        }
    }

    private async Task<bool> CheckAsync(PropertyToken<TModel>? changed, bool checkForm = false)
    {
        var context = _context!;
        var model = (TModel)context.Model;
        var session = _session!;
        var id = changed?.Id ?? Full;
        if (changed is null)
            CancelAll();
        else
        {
            Cancel(Full);
            Cancel(id);
        }

        using var request = new CancellationTokenSource();
        _pending.Add(id, request);
        try
        {
            if (changed is { } field)
            {
                var committed = await session.ValidateFieldChangedAsync(model, field, request.Token, _ruleSet);
                if (!IsCurrent() || committed.IsEmpty)
                    return false;
                ReplaceMessages(committed);
            }
            else
            {
                var result = await session.ValidateAllAsync(model, request.Token, _ruleSet);
                if (!IsCurrent())
                    return false;
                _progress?.Clear();
                ReplaceAll(result);
            }
            context.NotifyValidationStateChanged();
            if (!IsCurrent())
                return false;
            if (!checkForm)
                return true;

            Task<bool> validation;
            _checkingOtherValidators = true;
            try
            {
                validation = ValidateFormAsync(context, request.Token);
            }
            finally
            {
                _checkingOtherValidators = false;
            }
            return await validation && IsCurrent();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            if (!request.IsCancellationRequested)
                _pending.Remove(id);
        }

        bool IsCurrent() => !request.IsCancellationRequested && _session == session &&
            _context == context && ReferenceEquals(context.Model, model);
    }

    private void ReplaceAll(ValidationResult result)
    {
        ClearMessages();
        foreach (var error in result)
            AddMessage(error);
    }

    private void ReplaceMessages(PropertyMask mask)
    {
        if (mask == PropertyMask.All)
        {
            ClearMessages();
            foreach (var error in _session!.GetErrors())
                AddMessage(error);
            return;
        }
        Replace(mask.Low, 0);
        Replace(mask.High, 64);

        void Replace(ulong bits, int offset)
        {
            while (bits != 0)
            {
                var id = (ushort)(offset + BitOperations.TrailingZeroCount(bits));
                bits &= bits - 1;
                if (_messages.TryGetValue(id, out var store))
                    store.Clear();
                foreach (var error in _session!.GetErrors(id))
                    AddMessage(error);
            }
        }
    }

    private void AddMessage(ValidationError error)
    {
        if (!IncludeWarnings && error.Severity != ValidationSeverity.Error)
            return;
        if (!_messages.TryGetValue(error.PropertyId, out var store))
            _messages.Add(error.PropertyId, store = new ValidationMessageStore(_context!));
        store.Add(_context!.Field(error.PropertyPath), error.Message);
    }

    private void ClearMessages()
    {
        foreach (var store in _messages.Values)
            store.Clear();
    }

    private void Cancel(ushort id)
    {
        if (_pending.Remove(id, out var request))
            request.Cancel();
        if (id == Full)
            _progress?.Clear();
    }

    private void CancelAll()
    {
        foreach (var id in _pending.Keys)
            Cancel(id);
    }

    private void Detach()
    {
        if (_context is not { } context)
            return;
        _formRevision++;
        context.OnFieldChanged -= FieldChanged;
        context.OnValidationRequested -= ValidationRequested;
        _context = null;
        _session!.Dispose();
        _session = null;
        CancelAll();
        _progress?.Clear();
        _progress = null;
        ClearMessages();
        _messages.Clear();
        context.NotifyValidationStateChanged();
    }

    public void Dispose() => Detach();
}
