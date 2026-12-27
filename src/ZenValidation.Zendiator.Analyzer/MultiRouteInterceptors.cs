using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace ZenValidation.Zendiator.Analyzer;

internal static class MultiRouteInterceptors
{
    private record struct Call(string Path, int Start, int Length, string Request);

    public static void Register(IncrementalGeneratorInitializationContext context,
        IncrementalValueProvider<ImmutableArray<(string Namespace, MultiRoute Route)>> routes)
    {
        var calls = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SendAll" or "SendAllAsync" }
                        or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "SendAll" or "SendAllAsync" }
            },
            static (ctx, ct) => Candidate(ctx, ct))
            .Where(static call => call.HasValue)
            .Select(static (call, _) => call!.Value).Collect();

        var code = calls.Combine(routes).Combine(context.CompilationProvider)
            .Select(static (input, ct) => Emit(input.Left.Left, input.Left.Right, input.Right, ct));
        context.RegisterSourceOutput(code, static (spc, source) =>
        {
            if (source != null)
                spc.AddSource("ZenValidation.MultiInterceptors.g.cs", source);
        });
    }

    private static Call? Candidate(GeneratorSyntaxContext context, CancellationToken token)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        var receiver = call.Expression is MemberAccessExpressionSyntax access
            ? access.Expression : call.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression;
        var model = context.SemanticModel;
        if (receiver == null)
            return null;
        var type = model.GetTypeInfo(receiver, token).Type;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            type = nullable.TypeArguments[0];
        if (type?.Name != "Mediator" || model.GetSymbolInfo(call, token).Symbol != null)
            return null;
        var args = call.ArgumentList.Arguments;
        var argument = args.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "request") ?? args.FirstOrDefault();
        if (argument == null || model.GetTypeInfo(argument.Expression, token).Type is not INamedTypeSymbol request ||
            request.TypeKind == TypeKind.Error)
            return null;
        return new(call.SyntaxTree.FilePath, call.SpanStart, call.Span.Length, request.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }

    private static string? Emit(ImmutableArray<Call> calls, ImmutableArray<(string Namespace, MultiRoute Route)> routes,
        Compilation compilation, CancellationToken token)
    {
        if (calls.IsEmpty || routes.IsEmpty)
            return null;

        var declarations = new StringBuilder();
        var declared = new Dictionary<int, (string Namespace, MultiRoute Route)>();
        foreach (var group in routes.GroupBy(r => r.Namespace))
        {
            declarations.AppendLine($"namespace {group.Key} {{ partial interface IZendiator {{ }} sealed partial class Mediator : IZendiator {{");
            foreach (var item in group)
            {
                declared.Add(declarations.Length, item);
                declarations.AppendLine($"public {item.Route.Signature} => throw new global::System.NotSupportedException();");
            }
            declarations.AppendLine("} }");
        }
        var contracts = CSharpSyntaxTree.ParseText(declarations.ToString(),
            (CSharpParseOptions)compilation.SyntaxTrees.First().Options, cancellationToken: token);
        var binding = compilation.AddSyntaxTrees(contracts);
        var matches = new Dictionary<(string Namespace, MultiRoute Route), List<string>>();
        var sites = calls.ToLookup(c => c.Path);
        foreach (var tree in compilation.SyntaxTrees.Where(t => sites.Contains(t.FilePath)))
        {
            var root = tree.GetRoot(token);
            var model = binding.GetSemanticModel(tree);
            foreach (var site in sites[tree.FilePath])
            {
                if (site.Start + site.Length > root.FullSpan.Length ||
                    root.FindNode(new TextSpan(site.Start, site.Length), getInnermostNodeForTie: true) is not InvocationExpressionSyntax call ||
                    model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol method ||
                    method.DeclaringSyntaxReferences.FirstOrDefault() is not { } declaration ||
                    declaration.SyntaxTree != contracts || !declared.TryGetValue(declaration.Span.Start, out var match) ||
                    match.Route.Request != site.Request || model.GetInterceptableLocation(call, token) is not { } location)
                    continue;
                if (!matches.TryGetValue(match, out var list))
                    matches.Add(match, list = []);
                list.Add(location.GetInterceptsLocationAttributeSyntax());
            }
        }
        if (matches.Count == 0)
            return null;
        var methods = matches.Select((pair, i) => string.Join("\n", pair.Value.Distinct()) + "\n" + pair.Key.Route.Interceptor(pair.Key.Namespace, i));
        return $$"""
            // <auto-generated/>
            #nullable enable
            namespace System.Runtime.CompilerServices
            {
                [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : global::System.Attribute
                {
                    public InterceptsLocationAttribute(int version, string data) { }
                }
            }
            namespace ZenValidation.Generated
            {
                file static class MultiRouteInterceptors
                {
                    {{string.Join("\n", methods).Replace("\n", "\n        ")}}
                }
            }
            """;
    }
}
