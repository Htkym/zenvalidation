using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ZenValidation.CodeFixes;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FluentValidationMigrationAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Migration = new("ZVAL3001", "Migrate a FluentValidation validator",
        "Convert the constructor rules in '{0}' to a ZenValidation validator", "ZenValidation", DiagnosticSeverity.Info, true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Migration);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (!start.Compilation.ReferencedAssemblyNames.Any(name => name.Name == "ZenValidation") ||
                start.Compilation.GetTypeByMetadataName("FluentValidation.AbstractValidator`1")?.ContainingAssembly.Name != "FluentValidation" ||
                start.Compilation.GetTypeByMetadataName("ZenValidation.Validator`1")?.ContainingAssembly.Name != "ZenValidation.Abstractions")
                return;
            start.RegisterSyntaxNodeAction(static ctx =>
            {
                var declaration = (ClassDeclarationSyntax)ctx.Node;
                if (CanConvert(declaration, ctx.SemanticModel, ctx.CancellationToken))
                    ctx.ReportDiagnostic(Diagnostic.Create(Migration, declaration.Identifier.GetLocation(), declaration.Identifier.ValueText));
            }, SyntaxKind.ClassDeclaration);
        });
    }

    internal static bool CanConvert(ClassDeclarationSyntax type, SemanticModel model, CancellationToken token)
    {
        if (type.BaseList?.Types.Count != 1 || type.Members.Count != 1 || type.TypeParameterList != null ||
            type.ParameterList != null || type.Parent is TypeDeclarationSyntax || type.AttributeLists.Count != 0 ||
            type.Modifiers.Any(SyntaxKind.AbstractKeyword) || type.Modifiers.Any(SyntaxKind.FileKeyword) ||
            type.Members[0] is not ConstructorDeclarationSyntax
            {
                Body: { Statements.Count: > 0 } body, Initializer: null,
                AttributeLists.Count: 0, ParameterList.Parameters.Count: 0
            } constructor ||
            constructor.Modifiers.Count != 1 || !constructor.Modifiers.Any(SyntaxKind.PublicKeyword) || type.ContainsDirectives || type.ContainsDiagnostics ||
            model.GetDeclaredSymbol(type, token) is not { DeclaringSyntaxReferences.Length: 1, BaseType: { } baseType } ||
            !SymbolEqualityComparer.Default.Equals(baseType.OriginalDefinition, model.Compilation.GetTypeByMetadataName("FluentValidation.AbstractValidator`1")))
            return false;

        foreach (var statement in body.Statements)
        {
            if (statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call })
                return false;
            var hasRule = false;
            while (call.Expression is MemberAccessExpressionSyntax member)
            {
                if (member.Name is not IdentifierNameSyntax || member.Expression is not InvocationExpressionSyntax previous ||
                    model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol { ContainingAssembly.Name: "FluentValidation" } method ||
                    call.ArgumentList.Arguments.Any(a => a.NameColon != null) || !Supported(method.Name, call.ArgumentList, previous, model, token))
                    return false;
                hasRule |= method.Name is not ("WithErrorCode" or "WithMessage");
                call = previous;
            }
            if (!hasRule || call.Expression is not IdentifierNameSyntax { Identifier.ValueText: "RuleFor" } ||
                model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol { ContainingAssembly.Name: "FluentValidation" } ||
                call.ArgumentList.Arguments.Count != 1 || call.ArgumentList.Arguments[0].NameColon != null ||
                call.ArgumentList.Arguments[0].Expression is not LambdaExpressionSyntax
                { Body: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax parameter } selector } ||
                model.GetSymbolInfo(parameter, token).Symbol is not IParameterSymbol ||
                model.GetSymbolInfo(selector, token).Symbol is not (IPropertySymbol or IFieldSymbol))
                return false;
        }

        return true;
    }

    private static bool CanExpand(string message, InvocationExpressionSyntax previous)
    {
        if (message.IndexOf('{') < 0)
            return true;
        while (previous.Expression is MemberAccessExpressionSyntax
               { Name.Identifier.ValueText: "WithMessage" or "WithErrorCode", Expression: InvocationExpressionSyntax inner })
            previous = inner;
        if (previous.Expression is not MemberAccessExpressionSyntax rule)
            return false;
        var remainder = MessageTemplate.Expand(message, "", rule.Name.Identifier.ValueText, static _ => "");
        return remainder.IndexOf('{') < 0 && remainder.IndexOf('}') < 0;
    }

    private static bool Supported(string name, ArgumentListSyntax arguments, InvocationExpressionSyntax previous,
        SemanticModel model, CancellationToken token)
    {
        var args = arguments.Arguments;
        object? Constant(int i) => model.GetConstantValue(args[i].Expression, token).Value;
        return name switch
        {
            "NotNull" or "Null" or "NotEmpty" or "Empty" => args.Count == 0,
            "WithErrorCode" => args.Count == 1 && Constant(0) is string,
            "WithMessage" => args.Count == 1 && Constant(0) is string message && CanExpand(message, previous),
            "MinimumLength" or "MaximumLength" => args.Count == 1 && Constant(0) is int and >= 0,
            "Length" => args.Count == 2 && Constant(0) is int min && min >= 0 && Constant(1) is int max && max >= min,
            "Equal" or "NotEqual" or "GreaterThan" or "GreaterThanOrEqualTo" or "LessThan" or "LessThanOrEqualTo" =>
                args.Count == 1 && Constant(0) is int or long or decimal or string or bool or char,
            _ => false
        };
    }
}
