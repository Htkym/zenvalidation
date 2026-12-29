using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace ZenValidation.SourceGenerator;

internal sealed record Issue(int Code, string Path, int Start, int Length, int Row, int Column, int EndRow, int EndColumn)
{
    public static Issue At(int code, SyntaxNode node)
    {
        var line = node.GetLocation().GetLineSpan();
        return new(code, line.Path, node.SpanStart, node.Span.Length, line.StartLinePosition.Line,
            line.StartLinePosition.Character, line.EndLinePosition.Line, line.EndLinePosition.Character);
    }

    public Diagnostic Diagnostic(Compilation? compilation = null)
    {
        var span = new TextSpan(Start, Length);
        var matches = compilation?.SyntaxTrees.Where(tree => tree.FilePath == Path).Take(2).ToArray();
        var location = matches is { Length: 1 } ? Location.Create(matches[0], span)
            : Location.Create(Path, span, new LinePositionSpan(new(Row, Column), new(EndRow, EndColumn)));
        return Microsoft.CodeAnalysis.Diagnostic.Create(Descriptors[Code - 1], location);
    }

    private static DiagnosticDescriptor Rule(string id, string message, DiagnosticSeverity severity = DiagnosticSeverity.Error)
        => new(id, "Validator definition", message, "ZenValidation", severity, true);

    private static readonly DiagnosticDescriptor[] Descriptors =
    [
        Rule("ZVAL0001", "Use a partial class deriving from Validator<T> or KeyedValidator<TKey, T>"),
        Rule("ZVAL0002", "Use supported rule chains directly in DefineRules and express conditions with When or Unless"),
        Rule("ZVAL0003", "Select a property or field path rooted at the lambda parameter"),
        Rule("ZVAL0004", "Fix the invalid regular expression"),
        Rule("ZVAL0005", "Supply ordered bounds, nonnegative lengths and a scale between zero and precision"),
        Rule("ZVAL0006", "This validator contains async rules. Use IAsyncValidator<T> and await validation"),
        Rule("ZVAL0007", "The validator graph contains a cycle. Guard recursive calls against unbounded input", DiagnosticSeverity.Warning),
        Rule("ZVAL0008", "Choose a ZenValidator for this property or element type"),
        Rule("ZVAL0009", "Both operands select the same member", DiagnosticSeverity.Warning),
        Rule("ZVAL0010", "Pass a GeneratedRegex factory to avoid runtime pattern parsing", DiagnosticSeverity.Info),
        Rule("ZVAL0011", "Provide one accessible constructor for dependency injection"),
        Rule("ZVAL0012", "Passing the whole model to another method requires full revalidation", DiagnosticSeverity.Warning)
    ];
}
