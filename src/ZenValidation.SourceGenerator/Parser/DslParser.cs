using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ZenValidation.SourceGenerator;

internal sealed partial class DslParser(SemanticModel semantic, INamedTypeSymbol owner, INamedTypeSymbol parent,
    CancellationToken cancellation)
{
    private static readonly SymbolDisplayFormat CollectionTypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
    private readonly List<Issue> _issues = [];
    private readonly ValidatorDefinition _definition = new(owner.ToDisplayString(), TypeName(parent.TypeArguments.Last()),
        parent.Arity == 2 ? TypeName(parent.TypeArguments[0]) : null);
    private readonly Dictionary<string, ITypeSymbol> _memberTypes = [];
    private bool _stop;
    private int _next;

    private sealed class Unsupported(int code, SyntaxNode node) : Exception
    {
        public Issue Problem { get; } = Issue.At(code, node);
    }

    internal static string TypeName(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    internal static string Quote(string value) => SymbolDisplay.FormatLiteral(value, true);
    private static string Name(InvocationExpressionSyntax call) => ((MemberAccessExpressionSyntax)call.Expression).Name.Identifier.ValueText;
    private static ExpressionSyntax Arg(InvocationExpressionSyntax call, int index = 0)
        => call.ArgumentList.Arguments.Count > index ? call.ArgumentList.Arguments[index].Expression : throw new Unsupported(2, call);

    public static ParsedValidator Parse(GeneratorAttributeSyntaxContext ctx, CancellationToken ct)
    {
        var type = (INamedTypeSymbol)ctx.TargetSymbol;
        if (ctx.TargetNode is not ClassDeclarationSyntax cls || !cls.Modifiers.Any(SyntaxKind.PartialKeyword) ||
            type.BaseType is not { } parent || parent.OriginalDefinition.ToDisplayString() is not
                ("ZenValidation.Validator<T>" or "ZenValidation.KeyedValidator<TKey, TMessage>") ||
            type.Arity != 0 || type.IsAbstract)
            return new(type.ToDisplayString(), null, new([Issue.At(1, ctx.TargetNode)]));
        var method = type.GetMembers("DefineRules").OfType<IMethodSymbol>().FirstOrDefault(m => m.IsOverride);
        if (method?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(ct) is not MethodDeclarationSyntax syntax)
            return new(type.ToDisplayString(), null, new([Issue.At(2, cls)]));
        var semantic = syntax.SyntaxTree == ctx.SemanticModel.SyntaxTree ? ctx.SemanticModel :
            ctx.SemanticModel.Compilation.GetSemanticModel(syntax.SyntaxTree);
        var parser = new DslParser(semantic, type, parent, ct);
        try
        {
            parser._stop = ctx.Attributes[0].NamedArguments.Any(p => p.Key == "DefaultPropertyCascade" && Convert.ToInt32(p.Value.Value, CultureInfo.InvariantCulture) == 1);
            parser.Read(syntax, cls);
        }
        catch (Unsupported error)
        {
            parser._issues.Add(error.Problem);
        }
        var d = parser._definition;
        var valid = !parser._issues.Any(i => i.Code is not (7 or 9 or 10 or 12));
        return new(d.Name, valid ? ValidatorSnapshot.Create(d, parent.TypeArguments.Last().IsReferenceType) : null, new(parser._issues));
    }

    private void Read(MethodDeclarationSyntax method, ClassDeclarationSyntax cls)
    {
        var d = _definition;
        var ctors = owner.InstanceConstructors.Where(c => c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal).ToArray();
        if (ctors.Length != 1)
            throw new Unsupported(11, cls);
        d.Parameters.AddRange(ctors[0].Parameters.Select(p => TypeName(p.Type)));
        d.Namespace = owner.ContainingNamespace.IsGlobalNamespace ? "" : owner.ContainingNamespace.ToDisplayString();
        d.ClassName = owner.Name;
        foreach (var enclosing in cls.Ancestors().OfType<TypeDeclarationSyntax>().Reverse())
        {
            if (!enclosing.Modifiers.Any(SyntaxKind.PartialKeyword) || enclosing.TypeParameterList != null)
                throw new Unsupported(1, enclosing);
            d.Enclosing.Add($"partial {enclosing.Keyword.Text} {enclosing.Identifier.Text}");
        }
        d.Usings.AddRange(method.Ancestors().Reverse().SelectMany(n => n switch
        {
            CompilationUnitSyntax unit => unit.Usings.AsEnumerable(),
            BaseNamespaceDeclarationSyntax ns => ns.Usings.AsEnumerable(),
            _ => []
        }).Where(u => u.GlobalKeyword.IsKind(SyntaxKind.None)).Select(u => u.WithoutTrivia().ToString()));
        for (var t = parent.TypeArguments.Last() as INamedTypeSymbol; t != null; t = t.BaseType)
        {
            foreach (var member in t.GetMembers())
            {
                if (member.IsStatic || member.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal)
                    || member is not (IPropertySymbol { IsIndexer: false } or IFieldSymbol)
                    || d.Members.Contains(member.Name))
                    continue;
                d.Members.Add(member.Name);
                _memberTypes.Add(member.Name, member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type);
                var json = member.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() ==
                    "System.Text.Json.Serialization.JsonPropertyNameAttribute");
                if (json?.ConstructorArguments.FirstOrDefault().Value is string key)
                    d.JsonNames.Add(member.Name, key);
            }
        }
        ParseBody(method.Body ?? (SyntaxNode?)method.ExpressionBody?.Expression ?? throw new Unsupported(2, method),
            method.ParameterList.Parameters[0].Identifier.ValueText, new Context(d.Groups, "instance", "", -1, [], [], null));
        if (d.Groups.Count == 0)
            throw new Unsupported(2, method);
    }

    private sealed record Context(List<Group> Groups, string Instance, string Path, int Root, string[] Indices,
        string[] Conditions, string? RuleSet, ITypeSymbol? Element = null);

    private void ParseBody(SyntaxNode body, string builder, Context context)
    {
        if (body is BlockSyntax block)
        {
            foreach (var statement in block.Statements)
            {
                if (statement is not ExpressionStatementSyntax line)
                    throw new Unsupported(2, statement);
                ParseBody(line.Expression, builder, context);
            }
            return;
        }
        var chain = new Stack<InvocationExpressionSyntax>();
        var current = body;
        string? displayName = null;
        while (current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call)
        {
            if (!DirectCall(call) && (semantic.GetSymbolInfo(call, cancellation).Symbol is not IMethodSymbol method || method.IsExtensionMethod ||
                method.ContainingNamespace.ToDisplayString() != "ZenValidation" ||
                call.ArgumentList.Arguments.Any(a => a.NameColon != null && method.Parameters[call.ArgumentList.Arguments.IndexOf(a)].Name != a.NameColon.Name.Identifier.ValueText)))
                throw new Unsupported(2, call);
            if (Name(call) == "WithName")
            {
                var label = String(Arg(call));
                displayName ??= label;
            }
            else
                chain.Push(call);
            current = access.Expression;
        }
        if (current is not IdentifierNameSyntax id || id.Identifier.ValueText != builder || chain.Count == 0)
            throw new Unsupported(2, body);
        var first = chain.Peek();
        if (context.Element == null && Name(first) is "When" or "Unless" or "RuleSet")
        {
            if (chain.Count != 1 || Arg(first, 1) is not LambdaExpressionSyntax config)
                throw new Unsupported(2, first);
            var next = Name(first) == "RuleSet"
                ? context with
                {
                    RuleSet = String(Arg(first))
                }
                : context with
                {
                    Conditions = [.. context.Conditions, Condition(first, context.Instance)]
                };
            ParseBody(config.Body, Parameter(config), next);
            return;
        }

        var group = new Group(_next++, context.Instance, context.Indices, _stop, context.RuleSet);
        group.Conditions.AddRange(context.Conditions);
        context.Groups.Add(group);
        ITypeSymbol property;
        if (context.Element != null)
        {
            property = context.Element;
            group.ValueExpression = "item" + context.Indices.Last();
            group.Path = context.Path;
            group.Root = context.Root;
        }
        else if (Name(first) == "MustMatch" && _definition.Key != null)
        {
            group.Path = "Key";
            group.ValueExpression = "key";
            property = parent.TypeArguments[0];
            group.Root = Member("Key");
        }
        else
        {
            if (Name(chain.Pop()) is not ("For" or "ForMessage"))
                throw new Unsupported(2, first);
            var path = Selector(Arg(first));
            group.ValueExpression = Access(context.Instance, path);
            group.Path = context.Path.Length == 0 ? path : context.Path + "." + path;
            group.Root = context.Root >= 0 ? context.Root : Member(path.Split('.')[0]);
            property = context.Root < 0 && _memberTypes.TryGetValue(path, out var direct) ? direct :
                semantic.GetSymbolInfo(first, cancellation).Symbol is IMethodSymbol { TypeArguments.Length: 1 } selector
                    ? selector.TypeArguments[0] : throw new Unsupported(3, first);
            var parts = path.Split('.');
            for (int i = 1; i < parts.Length; i++)
            {
                var access = Arg(first).DescendantNodes().OfType<MemberAccessExpressionSyntax>().Reverse().ElementAt(i - 1);
                if (semantic.GetTypeInfo(access, cancellation).Type?.IsReferenceType == true)
                    group.Conditions.Add(Access(context.Instance, string.Join(".", parts.Take(i))) + " is not null");
            }
        }
        group.Member = group.Path.Split('.').Last().Split('[')[0];
        group.DisplayName = displayName ?? group.Member;
        if (context.Root < 0)
            Dependencies(group, body);
        var sourceRule = first;
        while (chain.Count != 0)
        {
            cancellation.ThrowIfCancellationRequested();
            var call = chain.Pop();
            switch (Name(call))
            {
                case "Cascade":
                    group.Stop = Integer(Arg(call)) == 1;
                    break;
                case "When":
                case "Unless":
                    var condition = Condition(call, context.Instance);
                    var scope = call.ArgumentList.Arguments.Count == 1 ? 0 : Integer(Arg(call, 1));
                    if (scope == 0)
                        group.Conditions.Add(condition);
                    else if (scope == 1 && group.Steps.LastOrDefault() is { } step)
                        group.Steps[group.Steps.Count - 1] = step with
                        {
                            Guard = step.Guard == null ? condition : step.Guard + " && " + condition
                        };
                    else
                        throw new Unsupported(2, call);
                    break;
                case "WithSeverity":
                case "WithMessage":
                case "WithErrorCode":
                    var last = group.Steps.LastOrDefault();
                    if (last?.Rule == null)
                        throw new Unsupported(2, call);
                    var arg = Arg(call);
                    if (Name(call) == "WithSeverity")
                        last.Rule.Severity = Integer(arg);
                    else if (Name(call) == "WithErrorCode")
                        last.Rule.Code = String(arg);
                    else if (semantic.GetConstantValue(arg, cancellation).Value is string text)
                    {
                        last.Rule.Dynamic = null;
                        last.Rule.Message = ExpandMessage(text, group.DisplayName, sourceRule);
                    }
                    else
                        last.Rule.Dynamic = Helper(arg, context.Instance, group.Value);
                    break;
                case "ForEach":
                case "ForEachValue":
                    var element = ((IMethodSymbol)semantic.GetSymbolInfo(call, cancellation).Symbol!).TypeArguments[0];
                    if (Arg(call) is not LambdaExpressionSyntax configure)
                        throw new Unsupported(2, call);
                    var index = "i" + _next++;
                    var kind = CollectionKind(property);
                    var loop = new Loop(index, kind, element.IsReferenceType && Name(call) == "ForEach",
                        property.ToDisplayString(CollectionTypeFormat), TypeName(element));
                    var nested = new Context(loop.Groups, Name(call) == "ForEach" ? "item" + index : context.Instance,
                        group.Path + "[{" + context.Indices.Length + "}]", group.Root, [.. context.Indices, index], [], context.RuleSet,
                        Name(call) == "ForEachValue" ? element : null);
                    ParseBody(configure.Body, Parameter(configure), nested);
                    if (loop.Groups.Count == 0)
                        throw new Unsupported(2, call);
                    group.Steps.Add(new(Loop: loop));
                    break;
                case "SetValidator":
                    group.Steps.Add(new(Child: ChildValidator(call, property)));
                    break;
                default:
                    sourceRule = call;
                    var rule = Check(group, property, call);
                    group.Steps.Add(new(Rule: rule));
                    _definition.Rules.Add(rule);
                    break;
            }
        }
        if (group.Steps.Count == 0)
            throw new Unsupported(2, first);
    }

    private static bool DirectCall(InvocationExpressionSyntax call)
    {
        if (((MemberAccessExpressionSyntax)call.Expression).Name is not IdentifierNameSyntax)
            return false;
        return Name(call) switch
        {
            "For" or "ForMessage" => call.ArgumentList.Arguments.Count == 1 && call.ArgumentList.Arguments[0] is { Expression: LambdaExpressionSyntax, NameColon: null },
            "NotEmpty" or "Empty" or "NotNull" or "Null" or "Email" or "IsInEnum" => call.ArgumentList.Arguments.Count == 0,
            _ => false
        };
    }

    private int Member(string name)
    {
        var members = _definition.Members;
        if (!members.Contains(name))
            members.Add(name);
        return members.IndexOf(name);
    }

    private static string CollectionKind(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol)
            return "Length";
        if (type.OriginalDefinition.ToDisplayString() == "System.Collections.Immutable.ImmutableArray<T>")
            return "Immutable";
        return type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IReadOnlyList<T>" or
            "System.Collections.Generic.List<T>" or "System.Collections.Generic.IList<T>" ? "Count" : "Enumerable";
    }
}
