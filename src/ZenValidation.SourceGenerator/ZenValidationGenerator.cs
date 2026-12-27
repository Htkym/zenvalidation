using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ZenValidation.SourceGenerator;

internal sealed record ParsedValidator(string Name, ValidatorSnapshot? Definition, EquatableArray<Issue> Issues);

internal sealed record ValidatorModel(string Name, string Model, string Source, string Registration, string Plan,
    bool Async, EquatableArray<Issue> Issues);

[Generator(LanguageNames.CSharp)]
public sealed class ZenValidationGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var validators = context.SyntaxProvider.ForAttributeWithMetadataName("ZenValidation.ZenValidatorAttribute",
            static (node, _) => node is TypeDeclarationSyntax,
            static (ctx, ct) => DslParser.Parse(ctx, ct))
            .WithTrackingName("ZenValidation.Validators");

        var outputs = validators.Select(static (v, _) =>
            v.Definition is { } d
                ? new ValidatorModel(d.Name, d.Model, ValidatorEmitter.Emit(d), ValidatorEmitter.Register(d), ValidatorEmitter.Plan(d), d.Async, v.Issues)
                : new ValidatorModel(v.Name, "", "", "", "", false, v.Issues)).WithTrackingName("ZenValidation.Emit");
        context.RegisterSourceOutput(outputs, static (ctx, model) =>
        {
            foreach (var issue in model.Issues)
                ctx.ReportDiagnostic(issue.Diagnostic());
            if (model.Source.Length != 0)
                ctx.AddSource(model.Name + ".g.cs", model.Source);
        });

        var calls = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddZenValidation" }
                    or IdentifierNameSyntax { Identifier.ValueText: "AddZenValidation" }
            },
            static (ctx, ct) => RegistrationInterceptorEmitter.Location(ctx, ct))
            .Where(static location => location != null)
            .WithTrackingName("ZenValidation.Registrations");
        var all = outputs.Collect();
        context.RegisterSourceOutput(calls.Collect().Combine(all), static (ctx, data) =>
        {
            if (!data.Left.IsEmpty)
                ctx.AddSource("ZenValidation.Registration.g.cs", RegistrationInterceptorEmitter.Emit(data.Left, data.Right));
        });
        context.RegisterSourceOutput(all, static (ctx, models) =>
            ctx.AddSource("ZenValidation.Plan.g.cs", PlanMarkdownEmitter.Emit(models)));

        var syncUses = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is CastExpressionSyntax { Type: GenericNameSyntax { Identifier.ValueText: "IValidator" } }
                or CastExpressionSyntax { Type: QualifiedNameSyntax { Right.Identifier.ValueText: "IValidator" } }
                or InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax
                { Name.Identifier.ValueText: "Validate" or "ValidateFirst" or "ValidateStatic" or "IsValid" or "ValidateTokens" or "ValidateMask" }
            },
            static (ctx, ct) =>
            {
                var expr = ctx.Node is CastExpressionSyntax cast ? cast.Expression :
                    ((MemberAccessExpressionSyntax)((InvocationExpressionSyntax)ctx.Node).Expression).Expression;
                var type = ctx.SemanticModel.GetTypeInfo(expr, ct).Type ?? ctx.SemanticModel.GetSymbolInfo(expr, ct).Symbol as ITypeSymbol;
                return type?.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "ZenValidation.ZenValidatorAttribute") == true
                    ? (Name: type.ToDisplayString(), Problem: Issue.At(6, ctx.Node)) : default;
            }).Where(static use => use.Name != null);
        context.RegisterSourceOutput(syncUses.Combine(all), static (ctx, pair) =>
        {
            if (pair.Right.Any(v => v.Async && v.Name == pair.Left.Name))
                ctx.ReportDiagnostic(pair.Left.Problem!.Diagnostic());
        });
    }
}
