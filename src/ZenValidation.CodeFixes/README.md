# ZenValidation.CodeFixes

Install this optional Roslyn package in the C# project where you edit validators or messages. It supplies editor actions and a FluentValidation migration diagnostic. It adds no runtime assemblies to your application.

```xml
<ItemGroup>
  <PackageReference Include="ZenValidation" Version="0.3.0" />
  <PackageReference Include="ZenValidation.CodeFixes" Version="0.3.0" PrivateAssets="all" />
</ItemGroup>
```

## Apply a code action

Open a diagnostic in your editor and review the preview. Each action edits one declaration at a time.

| Diagnostic | Edit |
| --- | --- |
| `ZVAL0001` | Add `partial` to a validator or its enclosing type. Fix an incompatible base class separately. |
| `ZVAL0010` | Replace a constant `Matches` argument with a method using `[GeneratedRegex]`. The method keeps the original one-second timeout. |
| `ZVAL2002` | Add a validation attribute to a message with an available validator. |
| `ZVAL2003` | Select a compatible synchronous or asynchronous validation attribute and keep its arguments. |
| `ZVAL3001` | Convert constructor rules from FluentValidation into a partial ZenValidation validator. |

The route actions require [ZenValidation.Zendiator](https://www.nuget.org/packages/ZenValidation.Zendiator/0.3.0). Check how the caller handles failure. An ordinary request, stream or notification uses a throwing guard. A compatible response union can return `ValidationFailed`, and `Validated<T>` supports synchronous inline validation. If an asynchronous rule requires a change to a synchronous dispatch contract, update the contract manually.

Actions can be unavailable for linked files, duplicate validators or an existing validation boundary. There is no Fix All operation.

## Migrate constructor rules

Keep FluentValidation installed while applying `ZVAL3001`. Start with a top-level, non-generic `AbstractValidator<T>` whose only member is a public parameterless constructor. Each statement must start with `RuleFor(x => x.Member)`.

The action handles simple null and empty checks, constant comparisons, length bounds, literal messages and error codes. It maps `MinimumLength` and `MaximumLength` to `MinLength` and `MaxLength`. Messages can use `{PropertyName}` or a constant supported by the preceding rule, such as `{MinLength}`. A loop, a custom extension, an unsupported predicate or a runtime placeholder such as `{PropertyValue}` keeps the whole constructor unchanged.

Update callers and service registrations separately. Compare error paths, messages and codes before removing old imports and package references.

[Migration example](https://github.com/Htkym/zenvalidation/blob/main/docs/migrating-from-fluentvalidation.md) · [Diagnostics](https://github.com/Htkym/zenvalidation/blob/main/docs/diagnostics.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
