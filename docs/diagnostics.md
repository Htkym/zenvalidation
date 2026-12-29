# ZenValidation compiler diagnostics and Zendiator route warnings

Search by diagnostic ID to find the failing rule, declaration or message route. Start with [the supported DSL](rules.md) and [Zendiator registration](zendiator.md).

If generated methods are missing, check that the project references `ZenValidation` with analyzers enabled. Use `dotnet build -p:ZenValidationEmitPlan=true` to [inspect the generated rule table](getting-started.md#inspect-the-validation-plan).

| ID | Severity | What to change |
| --- | --- | --- |
| ZVAL0001 | Error | Use a concrete, non-generic partial class deriving from `Validator<T>` or `KeyedValidator<TKey,T>`. Make enclosing types partial. |
| ZVAL0002 | Error | Write a supported chain directly in `DefineRules`. Replace control flow with `When`, `Unless` or `RuleSet`. |
| ZVAL0003 | Error | Select a field or property path, such as `x => x.Address.Zip`. Move computations into a predicate. |
| ZVAL0004 | Error | Correct the regular expression pattern. |
| ZVAL0005 | Error | Order range endpoints and check lengths, precision and scale. |
| ZVAL0006 | Error | Await the async validator. Check child validators for async rules. |
| ZVAL0007 | Warning | Break a cycle of child validators or guard calls against unbounded recursion. |
| ZVAL0008 | Error | Use a child validator for the selected type. Supply an injected child through a field, property or primary constructor. |
| ZVAL0009 | Warning | Compare two different members. |
| ZVAL0010 | Info | Pass a `GeneratedRegex` factory instead of a constant pattern to avoid runtime pattern parsing. |
| ZVAL0011 | Error | Keep one public or internal constructor for registration. |
| ZVAL0012 | Warning | Read the relevant members explicitly. An opaque model predicate triggers full revalidation. |
| ZVAL2001 | Error | Add a matching attributed validator to this compilation or a referenced assembly. |
| ZVAL2002 | Warning | Connect the route validator with a validation attribute or a module and marker. |
| ZVAL2003 | Error | Match the route, validator and attribute to a synchronous or asynchronous operation. |
| ZVAL2004 | Error | Return a response union or use a throwing attribute. |
| ZVAL2005 | Warning | Remove public setters on messages validated once before fan-out. |
| ZVAL2006 | Warning | Select one validation boundary for the same payload, including HTTP and mediator routes. |
| ZVAL3001 | Info | Review the proposed conversion of a supported FluentValidation constructor to `DefineRules`. |

The core generator ships with `ZenValidation`. The route analyzer ships with `ZenValidation.Zendiator`.
Check [route setup](zendiator.md) for the settings that apply to the named composition.
The optional editor package supplies the migration analyzer for `ZVAL3001`.

## Install editor fixes

Add this reference to the project that declares the validator or message. Keep the analyzer assets enabled.

```xml
<ItemGroup>
  <PackageReference Include="ZenValidation.CodeFixes" Version="0.3.0" PrivateAssets="all" />
</ItemGroup>
```

Apply one action at a time in a Roslyn editor. Review the preview before changing a route's failure contract.
The package provides no Fix All action.

| Diagnostic | Action |
| --- | --- |
| `ZVAL0001` | Add `partial` to eligible declarations, including enclosing types. |
| `ZVAL0010` | Replace a constant `Matches` pattern with a `[GeneratedRegex]` method using `RegexOptions.None` and the same one-second timeout. |
| `ZVAL2002` | Add a validation attribute to a local message with a single compatible validation mode. |
| `ZVAL2003` | Replace an incompatible message attribute while preserving its arguments. |
| `ZVAL3001` | [Move supported FluentValidation constructor rules](migrating-from-fluentvalidation.md#convert-a-validator-in-the-editor) into a partial validator. |

For a `Validated<T>` response, the action can select `[ValidateInline]`.
A response union that accepts `ValidationFailed` can use `[Validate]` or `[ValidateAsync]`.
A throwing route can use `[ValidateOrThrow]` or `[ValidateAsyncOrThrow]`.
If several validators match, or a synchronous route needs asynchronous validation, [configure the route manually](zendiator.md#choose-a-validation-attribute).
