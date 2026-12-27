# ZenValidation.Blazor

Use generated C# rules to validate interactive Blazor `EditForm` components on .NET 10 and .NET 11.
Register `builder.Services.AddZenValidation()` in the assembly containing your validators.

## Validate a form

Place the component inside an `EditForm` whose model is a `Booking` instance.

```razor
@using ZenValidation.Blazor

<ZenEditContextValidator TModel="Booking" @ref="validator" />
<ValidationSummary />
```

Declare the reference as `ZenEditContextValidator<Booking>? validator`.
For asynchronous rules, use `OnSubmit` and await `validator.ValidateAsync()` before saving. On .NET 11 this also waits for other asynchronous validators registered with the form.
Editing a field also rechecks dependent fields. The component rejects stale results when the model or input changes.

[Complete Blazor example](https://github.com/Htkym/zenvalidation/blob/main/docs/blazor-aspnetcore.md#validate-a-blazor-form) · [ValidationSession](https://github.com/Htkym/zenvalidation/blob/main/docs/rules.md#revalidate-a-form)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
