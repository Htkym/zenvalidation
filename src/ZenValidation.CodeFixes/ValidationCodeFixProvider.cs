using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace ZenValidation.CodeFixes;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ValidationCodeFixProvider)), Shared]
public sealed class ValidationCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create("ZVAL0001", "ZVAL0010", "ZVAL2002", "ZVAL2003", "ZVAL3001");

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var document = context.Document;
        var token = context.CancellationToken;
        var solution = document.Project.Solution;
        if (!solution.Workspace.CanApplyChange(ApplyChangesKind.ChangeDocument) || document is SourceGeneratedDocument ||
            document.FilePath != null && solution.GetDocumentIdsWithFilePath(document.FilePath).Length != 1 ||
            await document.GetSemanticModelAsync(token).ConfigureAwait(false) is not { } model)
            return;
        var root = await model.SyntaxTree.GetRootAsync(token).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Location.SourceTree != model.SyntaxTree)
                continue;
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            if (node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } type ||
                model.GetDeclaredSymbol(type, token) is not { } symbol)
                continue;

            switch (diagnostic.Id)
            {
                case "ZVAL0001" when node == type && CanAddPartial(type, symbol):
                    Register("Add partial modifier", MakePartial(type));
                    break;
                case "ZVAL0010" when type is ClassDeclarationSyntax validator && node is InvocationExpressionSyntax call &&
                    UseGeneratedRegex(validator, call, model, token) is { } updated:
                    Register("Use a GeneratedRegex method", updated);
                    break;
                case "ZVAL2002":
                case "ZVAL2003":
                    if (diagnostic.Properties.TryGetValue("ValidationAttribute", out var name) && name != null &&
                        SetValidation(type, symbol, name, diagnostic.Id == "ZVAL2002", model, token) is { } route)
                        Register("Use " + name, route);
                    break;
                case "ZVAL3001" when type is ClassDeclarationSyntax original &&
                    FluentValidationMigrationAnalyzer.CanConvert(original, model, token):
                    Register("Convert constructor rules to ZenValidation", Migrate(original, symbol.BaseType!, model));
                    break;
            }

            void Register(string title, TypeDeclarationSyntax change)
            {
                var edited = root.ReplaceNode(type, change.WithAdditionalAnnotations(Formatter.Annotation));
                var changed = document.WithSyntaxRoot(edited).Project.Solution;
                context.RegisterCodeFix(CodeAction.Create(title,
                    _ => Task.FromResult(solution.Workspace.CurrentSolution == solution ? changed : solution.Workspace.CurrentSolution),
                    "ZenValidation." + diagnostic.Id), diagnostic);
            }
        }
    }

    private static bool CanAddPartial(TypeDeclarationSyntax type, INamedTypeSymbol symbol)
    {
        if (type.Modifiers.Any(SyntaxKind.PartialKeyword) || type.TypeParameterList != null || type.Modifiers.Any(SyntaxKind.FileKeyword))
            return false;
        if (symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "ZenValidation.ZenValidatorAttribute"))
            return type is ClassDeclarationSyntax && !symbol.IsAbstract &&
                symbol.BaseType?.OriginalDefinition.ToDisplayString() is "ZenValidation.Validator<T>" or "ZenValidation.KeyedValidator<TKey, TMessage>";
        return symbol.GetTypeMembers().Length != 0;
    }

    private static TypeDeclarationSyntax MakePartial(TypeDeclarationSyntax declaration) =>
        declaration.Modifiers.Any(SyntaxKind.PartialKeyword) ? declaration :
        declaration.WithoutLeadingTrivia().AddModifiers(Token(SyntaxKind.PartialKeyword)).WithLeadingTrivia(declaration.GetLeadingTrivia());

    private static TypeDeclarationSyntax AddAttribute(TypeDeclarationSyntax declaration, NameSyntax name) =>
        declaration.WithoutLeadingTrivia().AddAttributeLists(AttributeList(SingletonSeparatedList(Attribute(name))))
            .WithLeadingTrivia(declaration.GetLeadingTrivia());

    private static ClassDeclarationSyntax? UseGeneratedRegex(ClassDeclarationSyntax validator, InvocationExpressionSyntax call,
        SemanticModel model, CancellationToken token)
    {
        if (call.ArgumentList.Arguments.Count != 1 || model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol
            { Name: "Matches", ContainingAssembly.Name: "ZenValidation.Abstractions", ContainingType.Name: "PropertyRuleBuilder" } ||
            model.GetConstantValue(call.ArgumentList.Arguments[0].Expression, token).Value is not string pattern ||
            model.Compilation.GetTypeByMetadataName("System.Text.RegularExpressions.GeneratedRegexAttribute") == null)
            return null;
        var name = AvailableName("ValidationPattern", validator, model, call.SpanStart);
        const string ns = "global::System.Text.RegularExpressions.";
        var literal = SymbolDisplay.FormatLiteral(pattern, true);
        var method = ParseMemberDeclaration(
            $"[{ns}GeneratedRegexAttribute({literal}, {ns}RegexOptions.None, 1000)] private static partial {ns}Regex {name}();")!;
        var argument = call.ArgumentList.Arguments[0];
        return validator.ReplaceNode(argument, Argument(IdentifierName(name)).WithTriviaFrom(argument)).AddMembers(method);
    }

    private static string AvailableName(string stem, TypeDeclarationSyntax declaration, SemanticModel model, int position)
    {
        var name = stem;
        for (var i = 2; model.LookupSymbols(position, name: name).Length != 0 ||
            declaration.DescendantTokens().Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == name); i++)
            name = stem + i.ToString(CultureInfo.InvariantCulture);
        return name;
    }

    private static TypeDeclarationSyntax? SetValidation(TypeDeclarationSyntax declaration, INamedTypeSymbol message,
        string name, bool add, SemanticModel model, CancellationToken token)
    {
        const string ns = "ZenValidation.Zendiator.";
        var target = model.Compilation.GetTypeByMetadataName(ns + name);
        if (target?.ContainingAssembly.Name != "ZenValidation.Zendiator" ||
            target.BaseType?.ToDisplayString() != ns + "ValidationSettingsAttribute")
            return null;
        var settings = message.GetAttributes().Where(a => a.AttributeClass?.BaseType?.ToDisplayString() ==
            ns + "ValidationSettingsAttribute").ToArray();
        var newName = ParseName("global::" + ns + name);
        if (add)
            return settings.Length == 0 ? AddAttribute(declaration, newName) : null;
        if (settings.Length != 1 || settings[0].AttributeClass?.Name == "ValidateInlineAttribute" ||
            settings[0].ApplicationSyntaxReference?.GetSyntax(token) is not AttributeSyntax current ||
            current.SyntaxTree != declaration.SyntaxTree || !declaration.Span.Contains(current.Span))
            return null;
        return declaration.ReplaceNode(current.Name, newName.WithTriviaFrom(current.Name));
    }

    private static ClassDeclarationSyntax Migrate(ClassDeclarationSyntax declaration, INamedTypeSymbol baseType, SemanticModel semantic)
    {
        var constructor = (ConstructorDeclarationSyntax)declaration.Members[0];
        var parameter = AvailableName("rules", declaration, semantic, constructor.SpanStart);
        var model = baseType.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var body = constructor.Body!;
        body = body.ReplaceNodes(body.DescendantNodes().OfType<IdentifierNameSyntax>(), (original, current) =>
            original.Parent is InvocationExpressionSyntax { Expression: var expression } && expression == original && original.Identifier.ValueText == "RuleFor"
                ? ParseExpression(parameter + ".For").WithTriviaFrom(current)
                : current.Identifier.ValueText switch
                {
                    "MinimumLength" when original.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax } =>
                        IdentifierName("MinLength").WithTriviaFrom(current),
                    "MaximumLength" when original.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax } =>
                        IdentifierName("MaxLength").WithTriviaFrom(current),
                    _ => current
                });
        var method = MethodDeclaration(PredefinedType(Token(SyntaxKind.VoidKeyword)), "DefineRules")
            .AddModifiers(Token(SyntaxKind.ProtectedKeyword), Token(SyntaxKind.OverrideKeyword))
            .AddParameterListParameters(Parameter(Identifier(parameter)).WithType(ParseTypeName($"global::ZenValidation.RuleBuilder<{model}>")))
            .WithBody(body).WithTriviaFrom(constructor);
        var oldBase = declaration.BaseList!.Types[0].Type;
        var updated = declaration.ReplaceNode(oldBase, ParseTypeName($"global::ZenValidation.Validator<{model}>").WithTriviaFrom(oldBase))
            .WithMembers(SingletonList<MemberDeclarationSyntax>(method));
        return (ClassDeclarationSyntax)AddAttribute(MakePartial(updated), ParseName("global::ZenValidation.ZenValidatorAttribute"));
    }
}
