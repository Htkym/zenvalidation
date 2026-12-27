using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ZenValidation.SourceGenerator;

internal sealed partial class DslParser
{
    private static string Parameter(LambdaExpressionSyntax lambda) => lambda switch
    {
        SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } single => single.ParameterList.Parameters[0].Identifier.ValueText,
        _ => throw new Unsupported(2, lambda)
    };

    private static string Selector(ExpressionSyntax expression)
    {
        if (expression is not LambdaExpressionSyntax lambda)
            throw new Unsupported(3, expression);
        var segments = new Stack<string>();
        var node = lambda.Body;
        while (node is MemberAccessExpressionSyntax access)
        {
            segments.Push(access.Name.Identifier.ValueText);
            node = access.Expression;
            while (node is PostfixUnaryExpressionSyntax postfix && postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression))
                node = postfix.Operand;
        }
        if (segments.Count == 0 || node is not IdentifierNameSyntax id || id.Identifier.ValueText != Parameter(lambda))
            throw new Unsupported(3, expression);
        return string.Join(".", segments);
    }

    private static string Access(string instance, string path) => instance + ".@" + path.Replace(".", ".@");
    private string String(ExpressionSyntax expression) => semantic.GetConstantValue(expression, cancellation).Value as string ?? throw new Unsupported(2, expression);
    private int Integer(ExpressionSyntax expression) => Convert.ToInt32(semantic.GetConstantValue(expression, cancellation).Value ?? throw new Unsupported(2, expression), CultureInfo.InvariantCulture);

    private string Condition(InvocationExpressionSyntax call, string instance)
        => (Name(call) == "Unless" ? "!" : "") + Helper(Arg(call), instance);

    private string Helper(ExpressionSyntax expression, params string[] arguments)
    {
        var invoke = (semantic.GetTypeInfo(expression, cancellation).ConvertedType as INamedTypeSymbol)?.DelegateInvokeMethod;
        if (invoke == null)
            throw new Unsupported(2, expression);
        var helper = "__Predicate" + _definition.Helpers.Count;
        var args = string.Join(", ", arguments);
        string[] names;
        string body;
        if (expression is LambdaExpressionSyntax lambda)
        {
            names = lambda is SimpleLambdaExpressionSyntax simple ? [simple.Parameter.Identifier.Text] :
                ((ParenthesizedLambdaExpressionSyntax)lambda).ParameterList.Parameters.Select(p => p.Identifier.Text).ToArray();
            body = lambda.Body is BlockSyntax ? lambda.Body.ToString() : "=> " + lambda.Body + ";";
        }
        else
        {
            if (arguments.Length > 0 && arguments[0] == "instance" && !_definition.Full)
            {
                _definition.Full = true;
                _issues.Add(Issue.At(12, expression));
            }
            names = invoke.Parameters.Select((_, i) => "arg" + i).ToArray();
            body = "=> " + expression + "(" + string.Join(", ", names) + ");";
        }
        var nullableFormat = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
        var parameters = invoke.Parameters.Select((p, i) => (p.RefKind == RefKind.In ? "in " : "") + p.Type.ToDisplayString(nullableFormat) + " " +
            (names[i] == "_" && names.Count(n => n == "_") > 1 ? "__discard" + i : names[i]));
        var modifier = expression is LambdaExpressionSyntax l && l.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) ? "async " : "";
        _definition.Helpers.Add($"private {modifier}{TypeName(invoke.ReturnType)} {helper}({string.Join(", ", parameters)}) {body}");
        return (_definition.Static ? "Singleton." : "") + helper + "(" + args + ")";
    }

    private void Dependencies(Group group, SyntaxNode body)
    {
        group.Reads.Add(group.Root);
        foreach (var expression in body.DescendantNodes().OfType<LambdaExpressionSyntax>().Concat(
            body.Ancestors().OfType<InvocationExpressionSyntax>().Where(c => c.Expression is MemberAccessExpressionSyntax &&
                Name(c) is "When" or "Unless").Select(c => Arg(c)).OfType<LambdaExpressionSyntax>()))
        {
            if (expression.Parent?.Parent?.Parent is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } call &&
                Name(call) is "For" or "ForMessage")
                continue;
            var parameter = (expression as SimpleLambdaExpressionSyntax)?.Parameter ??
                (expression as ParenthesizedLambdaExpressionSyntax)?.ParameterList.Parameters.FirstOrDefault();
            if (parameter == null || semantic.GetDeclaredSymbol(parameter, cancellation) is not IParameterSymbol symbol ||
                !SymbolEqualityComparer.Default.Equals(symbol.Type, parent.TypeArguments.Last()))
                continue;
            foreach (var id in expression.Body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (id.Identifier.ValueText != parameter.Identifier.ValueText ||
                    !SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(id, cancellation).Symbol, symbol))
                    continue;
                if (id.Parent is MemberAccessExpressionSyntax access && access.Expression == id &&
                    semantic.GetSymbolInfo(access, cancellation).Symbol is IPropertySymbol or IFieldSymbol)
                    group.Reads.Add(Member(access.Name.Identifier.ValueText));
                else if (!_definition.Full)
                {
                    _definition.Full = true;
                    _issues.Add(Issue.At(12, id));
                }
            }
        }
    }

    private Child ChildValidator(InvocationExpressionSyntax call, ITypeSymbol property)
    {
        if (semantic.GetSymbolInfo(call, cancellation).Symbol is not IMethodSymbol method ||
            method.TypeArguments[0] is not INamedTypeSymbol type ||
            type.BaseType?.OriginalDefinition.ToDisplayString() != "ZenValidation.Validator<T>" ||
            !SymbolEqualityComparer.Default.Equals(type.BaseType.TypeArguments[0], property) ||
            !type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "ZenValidation.ZenValidatorAttribute"))
            throw new Unsupported(8, call);
        var receiver = TypeName(type);
        if (!type.InstanceConstructors.Any(c => c.Parameters.Length == 0))
        {
            var field = owner.GetMembers().FirstOrDefault(m => !m.IsImplicitlyDeclared && (m is IFieldSymbol f && SymbolEqualityComparer.Default.Equals(f.Type, type)
                || m is IPropertySymbol p && SymbolEqualityComparer.Default.Equals(p.Type, type)));
            var parameter = owner.InstanceConstructors.SelectMany(c => c.Parameters).FirstOrDefault(p =>
                SymbolEqualityComparer.Default.Equals(p.Type, type) && p.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation).Parent?.Parent is ClassDeclarationSyntax);
            receiver = field?.Name ?? parameter?.Name ?? throw new Unsupported(8, call);
            if (_definition.Static)
                receiver = "Singleton." + receiver;
        }
        var child = new Child(TypeName(type), receiver, IsAsync(type, new(SymbolEqualityComparer.Default) { owner }, call),
            _definition.Children.Count, property.IsReferenceType);
        _definition.Children.Add(child);
        return child;
    }

    private bool IsAsync(INamedTypeSymbol type, HashSet<INamedTypeSymbol> path, SyntaxNode root)
    {
        if (!path.Add(type))
        {
            _issues.Add(Issue.At(7, root));
            return false;
        }
        var async = type.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() == "ZenValidation.IAsyncValidator<T>");
        foreach (var method in type.GetMembers("DefineRules").OfType<IMethodSymbol>())
        {
            if (method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation) is not MethodDeclarationSyntax definition)
                continue;
            var model = semantic.Compilation.GetSemanticModel(definition.SyntaxTree);
            foreach (var call in definition.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c => c.Expression is MemberAccessExpressionSyntax))
            {
                if (Name(call) == "MustAsync")
                    async = true;
                if (Name(call) == "SetValidator" && model.GetSymbolInfo(call, cancellation).Symbol is IMethodSymbol nested &&
                    nested.TypeArguments.FirstOrDefault() is INamedTypeSymbol next)
                    async |= IsAsync(next, path, root);
            }
        }
        path.Remove(type);
        return async;
    }
}
