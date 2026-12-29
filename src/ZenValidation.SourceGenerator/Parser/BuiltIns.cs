using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ZenValidation.SourceGenerator;

internal sealed partial class DslParser
{
    private Rule Check(Group g, ITypeSymbol property, InvocationExpressionSyntax call)
    {
        var name = RuleName(call);
        var v = g.Value;
        var nullable = property is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
        var type = nullable ? ((INamedTypeSymbol)property).TypeArguments[0] : property;
        var value = nullable ? v + ".Value" : v;
        var guard = nullable || type.IsReferenceType ? v + " is not null && " : "";
        var id = _definition.Rules.Count;
        Rule Make(string condition, string description, bool skipNull = false) => new(id, g, name, condition, $"'{g.DisplayName}' {description}.")
        {
            SkipNull = skipNull && (nullable || type.IsReferenceType)
        };
        switch (name)
        {
            case "Null":
            case "NotNull":
                var required = name == "NotNull";
                var nullRule = Make(nullable || type.IsReferenceType ? v + (required ? " is null" : " is not null") :
                    required ? "false" : "true", required ? "must not be null" : "must be null");
                if (required)
                    nullRule.Constraints["IsRequired"] = "true";
                return nullRule;
            case "Empty":
            case "NotEmpty":
                var count = CollectionCount(property, v);
                var empty = Empty(property, v, count);
                var nonempty = name == "NotEmpty";
                var emptyRule = Make(nonempty ? empty : "!(" + empty + ")", nonempty ? "must not be empty" : "must be empty");
                if (nonempty)
                {
                    emptyRule.Constraints["IsRequired"] = "true";
                    if (property.SpecialType == SpecialType.System_String || property is IArrayTypeSymbol || count != null || CollectionKind(property) == "Immutable")
                        emptyRule.Constraints["MinLength"] = "1";
                }
                return emptyRule;
            case "Length":
            case "ExactLength":
            case "MinLength":
            case "MaxLength":
                var min = name == "MaxLength" ? 0 : Integer(Arg(call));
                var max = name == "MinLength" ? int.MaxValue : Integer(Arg(call, name == "Length" ? 1 : 0));
                if (min < 0 || max < min)
                    throw new Unsupported(5, call);
                var target = nullable ? v + "!.Value" : v + "!";
                var size = CollectionCount(type, target);
                if (size == null && type is not IArrayTypeSymbol && type.GetMembers("Length").Length == 0)
                    throw new Unsupported(2, call);
                size ??= target + ".Length";
                var unit = type.SpecialType == SpecialType.System_String ? "characters" : "items";
                var test = min == 0 ? $"{size} > {max}" : max == int.MaxValue ? $"{size} < {min}" :
                    $"unchecked((uint)({size} - {min})) > {max - min}U";
                var length = Make(test, min == 0 ? $"must be {max} {unit} or fewer" :
                    max == int.MaxValue ? $"must have at least {min} {unit}" : $"must have between {min} and {max} {unit}", skipNull: true);
                if (min > 0)
                    length.Constraints["MinLength"] = min.ToString(CultureInfo.InvariantCulture);
                if (max < int.MaxValue)
                    length.Constraints["MaxLength"] = max.ToString(CultureInfo.InvariantCulture);
                return length;
            case "Email":
                var email = Make($"!global::ZenValidation.Internal.ZenTextRules.IsValidEmail({v})", "is not a valid email address", skipNull: true);
                email.Constraints["Format"] = "\"email\"";
                return email;
            case "Matches":
                var pattern = semantic.GetConstantValue(Arg(call), cancellation).Value as string;
                string regex;
                if (pattern != null)
                {
                    try
                    {
                        _ = new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
                    }
                    catch (ArgumentException) { throw new Unsupported(4, call); }
                    _issues.Add(Issue.At(10, call));
                    regex = "__Regex" + id;
                    _definition.Helpers.Add($"private static readonly global::System.Text.RegularExpressions.Regex {regex} = new({Quote(pattern)}, global::System.Text.RegularExpressions.RegexOptions.None, global::System.TimeSpan.FromSeconds(1));");
                }
                else
                {
                    var factory = Arg(call);
                    regex = Helper(factory);
                    if (semantic.GetSymbolInfo(factory, cancellation).Symbol is IMethodSymbol method)
                        pattern = method.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() ==
                            "System.Text.RegularExpressions.GeneratedRegexAttribute")?.ConstructorArguments.FirstOrDefault().Value as string;
                }
                var match = Make($"!{regex}.IsMatch({v}.AsSpan())", "has an invalid format", skipNull: true);
                if (pattern != null)
                    match.Constraints["Pattern"] = Quote(pattern);
                return match;
            case "PrecisionScale":
                var precision = Integer(Arg(call));
                var scale = Integer(Arg(call, 1));
                if (precision <= 0 || scale < 0 || scale > precision)
                    throw new Unsupported(5, call);
                var trim = call.ArgumentList.Arguments.Count == 3 ? Constant(Arg(call, 2)) : "false";
                return Make(guard + $"global::ZenValidation.Internal.ZenDecimalRules.ExceedsPrecisionScale({value}, {precision}, {scale}, {trim})",
                    $"must fit precision {precision} and scale {scale}");
            case "IsEnumName":
                if (type.SpecialType != SpecialType.System_String ||
                    semantic.GetSymbolInfo(call, cancellation).Symbol is not IMethodSymbol enumMethod ||
                    enumMethod.TypeArguments[0] is not { TypeKind: TypeKind.Enum } enumType)
                    throw new Unsupported(2, call);
                var names = enumType.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => Quote(f.Name)).ToArray();
                return Make(guard + (names.Length == 0 ? "true" : $"{v} is not ({string.Join(" or ", names)})"), "is not a defined name");
            case "IsInEnum":
                if (type.TypeKind != TypeKind.Enum)
                    throw new Unsupported(2, call);
                var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                    .GroupBy(f => f.ConstantValue).Select(set => TypeName(type) + ".@" + set.First().Name).ToArray();
                bool flags = type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute");
                return Make(guard + (flags ? $"({value} & ~({(fields.Length == 0 ? "(" + TypeName(type) + ")0" : string.Join(" | ", fields))})) != 0" :
                    fields.Length == 0 ? "true" : $"{value} is not ({string.Join(" or ", fields)})"), "is not a defined value");
            case "Must":
                var predicate = (INamedTypeSymbol)semantic.GetTypeInfo(Arg(call), cancellation).ConvertedType!;
                var args = predicate.DelegateInvokeMethod?.Parameters.Length == 1 ? new[] { v } : [g.Instance, v];
                return Make("!" + Helper(Arg(call), args), "is invalid");
            case "MustMatch":
                return Make("!" + Helper(Arg(call), v, g.Instance), "does not match the message");
            case "MustAsync":
                var asyncPredicate = (INamedTypeSymbol)semantic.GetTypeInfo(Arg(call), cancellation).ConvertedType!;
                var asyncArgs = asyncPredicate.DelegateInvokeMethod?.Parameters.Length == 2
                    ? new[] { v, "cancellationToken" } : [g.Instance, v, "cancellationToken"];
                return Make(Helper(Arg(call), asyncArgs), "is invalid");
            case "Equal":
            case "NotEqual":
            case "GreaterThan":
            case "GreaterThanOrEqualTo":
            case "LessThan":
            case "LessThanOrEqualTo":
            case "InclusiveBetween":
            case "ExclusiveBetween":
                return Compare(g, property, call);
            default:
                throw new Unsupported(2, call);
        }
    }

    private static string RuleName(InvocationExpressionSyntax call) => Name(call) switch
    {
        "MinimumLength" => "MinLength",
        "MaximumLength" => "MaxLength",
        var name => name
    };

    private string ExpandMessage(string text, string displayName, InvocationExpressionSyntax source)
    {
        if (text.IndexOf('{') < 0)
            return text;
        return Regex.Replace(text, @"\{(PropertyName|MinLength|MaxLength|ComparisonValue)\}", match =>
        {
            if (match.Value == "{PropertyName}")
                return displayName;
            var index = (match.Value, RuleName(source)) switch
            {
                ("{MinLength}", "MinLength" or "Length" or "ExactLength") => 0,
                ("{MaxLength}", "MaxLength" or "ExactLength") => 0,
                ("{MaxLength}", "Length") => 1,
                ("{ComparisonValue}", "Equal" or "NotEqual" or "GreaterThan" or "GreaterThanOrEqualTo" or "LessThan" or "LessThanOrEqualTo") => 0,
                _ => -1
            };
            return index >= 0 && semantic.GetConstantValue(Arg(source, index), cancellation) is { HasValue: true } constant
                ? Convert.ToString(constant.Value, CultureInfo.InvariantCulture) ?? "" : match.Value;
        });
    }

    private static string? CollectionCount(ITypeSymbol type, string value)
    {
        if (type is not INamedTypeSymbol named || type.SpecialType == SpecialType.System_String || CollectionKind(type) == "Immutable")
            return null;
        var collection = new[] { named }.Concat(type.AllInterfaces).FirstOrDefault(i =>
            i.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.ICollection<T>" or
                "System.Collections.Generic.IReadOnlyCollection<T>" or "System.Collections.ICollection");
        if (collection == null)
            return null;
        var owner = named.FindImplementationForInterfaceMember(collection.GetMembers("Count")[0])
            is IPropertySymbol { DeclaredAccessibility: Accessibility.Public, Name: "Count" } property
            ? property.ContainingType : collection;
        return SymbolEqualityComparer.Default.Equals(type, owner)
            ? value + ".Count"
            : $"(({owner.ToDisplayString(CollectionTypeFormat)}){value}).Count";
    }

    private static string Empty(ITypeSymbol type, string value, string? count)
    {
        if (type.SpecialType == SpecialType.System_String)
            return $"global::ZenValidation.Internal.ZenTextRules.IsBlank({value})";
        if (type.ToDisplayString() == "System.Guid")
            return $"{value} == global::System.Guid.Empty";
        if (type is IArrayTypeSymbol)
            return $"{value} is null or {{ Length: 0 }}";
        if (CollectionKind(type) == "Immutable")
            return $"{value}.IsDefaultOrEmpty";
        if (count != null)
            return $"{(type.IsReferenceType ? value + " is null || " : "")}{count} == 0";
        if (type is INamedTypeSymbol named && (named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T ||
            type.AllInterfaces.Any(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)))
            return $"{(type.IsReferenceType ? value + " is null || " : "")}!global::System.Linq.Enumerable.Any({value})";
        return $"global::System.Collections.Generic.EqualityComparer<{TypeName(type)}>.Default.Equals({value}, default)";
    }

    private string Constant(ExpressionSyntax expression)
    {
        var constant = semantic.GetConstantValue(expression, cancellation);
        if (expression is DefaultExpressionSyntax || expression.RawKind == (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.DefaultLiteralExpression)
            return "default(" + TypeName(semantic.GetTypeInfo(expression, cancellation).ConvertedType!) + ")";
        if (!constant.HasValue)
        {
            if (semantic.GetSymbolInfo(expression, cancellation).Symbol is { IsStatic: true } symbol && symbol is IFieldSymbol or IPropertySymbol)
                return TypeName(symbol.ContainingType!) + ".@" + symbol.Name;
            throw new Unsupported(2, expression);
        }
        if (constant.Value == null)
            return "null";
        var type = semantic.GetTypeInfo(expression, cancellation).Type;
        if (type?.TypeKind == TypeKind.Enum)
            return "(" + TypeName(type) + ")" + constant.Value;
        return constant.Value switch
        {
            string text => Quote(text),
            char c => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(c, true),
            bool b => b ? "true" : "false",
            decimal m => m.ToString(CultureInfo.InvariantCulture) + "m",
            double d => d.ToString("R", CultureInfo.InvariantCulture) + "d",
            float f => f.ToString("R", CultureInfo.InvariantCulture) + "f",
            _ => Convert.ToString(constant.Value, CultureInfo.InvariantCulture)!
        };
    }

    private Rule Compare(Group g, ITypeSymbol type, InvocationExpressionSyntax call)
    {
        var name = Name(call);
        var v = g.Value;
        var arg = Arg(call);
        var path = arg is LambdaExpressionSyntax ? Selector(arg) : null;
        if (path == g.Path)
            _issues.Add(Issue.At(9, arg));
        var rhs = path == null ? Constant(arg) : Access(g.Instance, path);
        var nameOfArg = path ?? Convert.ToString(semantic.GetConstantValue(arg, cancellation).Value, CultureInfo.InvariantCulture) ?? rhs;
        Rule Make(string condition, string description) => new(_definition.Rules.Count, g, name, condition, $"'{g.DisplayName}' {description}.");
        if (name is "Equal" or "NotEqual")
            return Make((name == "Equal" ? "!" : "") + $"global::System.Collections.Generic.EqualityComparer<{TypeName(type)}>.Default.Equals({v}, {rhs})",
                (name == "Equal" ? "must equal" : "must not equal") + $" '{nameOfArg}'");

        bool direct = type.SpecialType is >= SpecialType.System_Char and <= SpecialType.System_Double ||
            type.GetMembers("op_GreaterThan").Length > 0 || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        string Test(string op, string other) => direct ? $"!({v} {op} {other})" :
            $"!(global::System.Collections.Generic.Comparer<{TypeName(type)}>.Default.Compare({v}, {other}) {op} 0)";
        var guard = type.IsReferenceType || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ? $"{v} is not null && " : "";
        var lower = name is "GreaterThan" or "GreaterThanOrEqualTo" or "InclusiveBetween" or "ExclusiveBetween";
        var strict = name is "GreaterThan" or "LessThan" or "ExclusiveBetween";
        var op = (lower ? ">" : "<") + (strict ? "" : "=");
        var condition = Test(op, rhs);
        var description = $"must be {(lower ? "greater" : "less")} than{(strict ? "" : " or equal to")} '{nameOfArg}'";
        var a = semantic.GetConstantValue(arg, cancellation).Value;
        object? b = null;
        if (call.ArgumentList.Arguments.Count == 2)
        {
            var end = Arg(call, 1);
            b = semantic.GetConstantValue(end, cancellation).Value;
            if (a is IComparable c && b?.GetType() == a.GetType() && (c.CompareTo(b) > 0 || (strict && c.CompareTo(b) == 0)))
                throw new Unsupported(5, call);
            condition = $"({condition} || {Test(strict ? "<" : "<=", Constant(end))})";
            description = $"must be between '{nameOfArg}' and '{b}'";
        }
        var rule = Make(guard + condition, description);
        void Bound(string key, object? bound)
        {
            if (bound == null || bound is string or char or bool)
                return;
            rule.Constraints[key] = Convert.ToDouble(bound, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture) + "d";
            if (strict)
                rule.Constraints["Exclusive" + key] = "true";
        }
        Bound(lower ? "Minimum" : "Maximum", a);
        Bound("Maximum", b);
        return rule;
    }
}
