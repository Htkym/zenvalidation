using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;
using ZenValidation.SourceGenerator;
using ZenValidation.Zendiator.Analyzer;

namespace ZenValidation.CodeFixes.Tests;

public sealed class CodeFixTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);
    private static readonly MetadataReference[] References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)).ToArray();

    private static Document Open(AdhocWorkspace workspace, string source)
    {
        var project = workspace.AddProject("Application", LanguageNames.CSharp).WithMetadataReferences(References)
            .WithParseOptions(ParseOptions)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
        var document = project.AddDocument("Input.cs", SourceText.From(source, Encoding.UTF8), filePath: "Input.cs");
        Assert.True(workspace.TryApplyChanges(document.Project.Solution));
        return workspace.CurrentSolution.GetDocument(document.Id)!;
    }

    private static ISourceGenerator RegexGenerator()
    {
        var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "System.Text.RegularExpressions.Generator.dll"));
        var generator = Assert.Single(assembly.GetTypes(), t => typeof(IIncrementalGenerator).IsAssignableFrom(t));
        return ((IIncrementalGenerator)Activator.CreateInstance(generator, nonPublic: true)!).AsSourceGenerator();
    }

    private static async Task<(Compilation Compilation, ImmutableArray<Diagnostic> Diagnostics)> Inspect(Document input, bool regex = false)
    {
        var compilation = (await input.Project.GetCompilationAsync(Token))!;
        var generators = new List<ISourceGenerator> { new ZenValidationGenerator().AsSourceGenerator() };
        if (regex)
            generators.Add(RegexGenerator());
        CSharpGeneratorDriver.Create(generators, parseOptions: ParseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, Token);
        var analysis = output.WithAnalyzers([new ZendiatorRouteValidationAnalyzer(), new FluentValidationMigrationAnalyzer()]);
        var all = diagnostics.AddRange(await analysis.GetAnalyzerDiagnosticsAsync(Token));
        Assert.DoesNotContain(all, d => d.Id is "AD0001" or "CS8785");
        return (output, all);
    }

    private static async Task<List<CodeAction>> Actions(Document document, string id)
    {
        var (_, diagnostics) = await Inspect(document);
        var diagnostic = Assert.Single(diagnostics, d => d.Id == id);
        Assert.Same(await document.GetSyntaxTreeAsync(Token), diagnostic.Location.SourceTree);
        var actions = new List<CodeAction>();
        await new ValidationCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), Token));
        return actions;
    }

    private static async Task<string> Apply(string source, string id, string? probe = null)
    {
        using var workspace = new AdhocWorkspace();
        var input = Open(workspace, source);
        var action = Assert.Single(await Actions(input, id));
        var change = Assert.Single((await action.GetOperationsAsync(Token)).OfType<ApplyChangesOperation>());
        Assert.True(workspace.TryApplyChanges(change.ChangedSolution));
        var edited = workspace.CurrentSolution.GetDocument(input.Id)!;
        var (compilation, diagnostics) = await Inspect(edited, id == "ZVAL0010");
        Assert.Empty(diagnostics.Where(d => d.Id == id || d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning));
        if (probe != null)
            compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
                "public static class Probe { public static bool Check() => " + probe + "; }", ParseOptions, cancellationToken: Token));
        using var image = new MemoryStream();
        var result = compilation.Emit(image, cancellationToken: Token);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        if (probe != null)
        {
            image.Position = 0;
            var context = new AssemblyLoadContext(null, isCollectible: true);
            try
            {
                var method = context.LoadFromStream(image).GetType("Probe")!.GetMethod("Check")!;
                Assert.Equal(true, method.Invoke(null, null));
            }
            finally
            {
                context.Unload();
            }
        }

        return (await edited.GetTextAsync(Token)).ToString();
    }

    [Fact]
    public async Task Adds_partial_at_the_reported_validator_or_enclosing_type()
    {
        await Apply("""
            using ZenValidation;
            public record Input(string Code);
            [ZenValidator] public sealed class Rules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Code).NotEmpty();
            }
            """, "ZVAL0001", "Rules.IsValid(new Input(\"AB\")) && !Rules.IsValid(new Input(\"\"))");

        await Apply("""
            using ZenValidation;
            public record Input(string Code);
            public class Outer
            {
                [ZenValidator] public partial class Rules : Validator<Input>
                {
                    protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Code).NotEmpty();
                }
            }
            """, "ZVAL0001", "!Outer.Rules.IsValid(new Input(\"\"))");
    }

    [Fact]
    public async Task Partial_does_not_repair_an_unrelated_base()
    {
        using var workspace = new AdhocWorkspace();
        var input = Open(workspace, "[ZenValidation.ZenValidator] public class Input { }");
        Assert.Empty(await Actions(input, "ZVAL0001"));
    }

    [Fact]
    public async Task Generates_a_unique_factory_with_the_original_pattern_and_timeout()
    {
        var text = await Apply("""
            using ZenValidation;
            public record Input(string Code);
            [ZenValidator] public partial class Rules : Validator<Input>
            {
                private const string ValidationPattern = @"^A\d{2}$";
                protected override void DefineRules(RuleBuilder<Input> r) =>
                    r.For(x => x.Code).NotEmpty().Matches(ValidationPattern).WithErrorCode("FORMAT");
            }
            """, "ZVAL0010", """Rules.IsValid(new Input("A10")) && Rules.Validate(new Input("X"))[0].ErrorCode == "FORMAT" """);
        Assert.Contains("RegexOptions.None, 1000", text);
        Assert.Contains(".Matches(ValidationPattern2)", text);
    }

    [Theory]
    [InlineData("IRequest<int>", "ValidateOrThrowAttribute")]
    [InlineData("ISyncRequest<Validated<int>>", "ValidateInlineAttribute")]
    [InlineData("INotification", "ValidateOrThrowAttribute")]
    [InlineData("IStreamRequest<int>", "ValidateOrThrowAttribute")]
    public async Task Attaches_validation_to_the_message(string contract, string expected)
    {
        var text = await Apply($$"""
            using ZenValidation;
            using ZenValidation.Zendiator;
            using Zendiator;
            public record Input(int Id) : {{contract}};
            [ZenValidator] public partial class Rules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Id).GreaterThan(0);
            }
            """, "ZVAL2002");
        Assert.Contains("[global::ZenValidation.Zendiator." + expected + "]", text);
    }

#if NET11_0
    [Fact]
    public async Task Chooses_a_typed_validation_failure_for_a_response_union()
    {
        var text = await Apply("""
            using ZenValidation;
            using ZenValidation.Zendiator;
            using Zendiator;
            public record Input(int Id) : IRequest<Reply>;
            public record Accepted(int Id);
            public union Reply(Accepted, ValidationFailed);
            [ZenValidator] public partial class Rules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Id).GreaterThan(0);
            }
            """, "ZVAL2002");
        Assert.Contains("[global::ZenValidation.Zendiator.ValidateAttribute]", text);
    }
#endif

    [Fact]
    public async Task Does_not_apply_an_obsolete_action_after_an_edit()
    {
        using var workspace = new AdhocWorkspace();
        var input = Open(workspace, """
            using ZenValidation;
            public record Input(int Id);
            [ZenValidator] public class Rules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Id).GreaterThan(0);
            }
            """);
        var action = Assert.Single(await Actions(input, "ZVAL0001"));
        const string replacement = "public record NewInput(string Code);";
        Assert.True(workspace.TryApplyChanges(input.WithText(SourceText.From(replacement)).Project.Solution));
        var operation = Assert.Single((await action.GetOperationsAsync(Token)).OfType<ApplyChangesOperation>());
        Assert.Equal(replacement, (await operation.ChangedSolution.GetDocument(input.Id)!.GetTextAsync(Token)).ToString());
    }

    [Fact]
    public async Task Rejects_ambiguous_validator_registrations()
    {
        using var workspace = new AdhocWorkspace();
        var input = Open(workspace, """
            using ZenValidation;
            using Zendiator;
            public record Input(int Id) : IRequest<int>;
            [ZenValidator] public partial class First : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Id).GreaterThan(0);
            }
            [ZenValidator] public partial class Second : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Id).LessThan(10);
            }
            """);
        Assert.Empty(await Actions(input, "ZVAL2002"));
    }

    [Fact]
    public async Task Changes_to_the_async_guard_without_resetting_settings()
    {
        var text = await Apply("""
            using ZenValidation;
            using ZenValidation.Zendiator;
            using Zendiator;
            using System.Threading.Tasks;
            [ValidateOrThrow(FailFast = true, RuleSet = "new")]
            public record Input(int Id) : IRequest;
            [ZenValidator] public partial class Rules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) =>
                    r.For(x => x.Id).MustAsync((_, n, ct) => new ValueTask<bool>(n > 0));
            }
            """, "ZVAL2003");
        Assert.Contains("""ValidateAsyncOrThrowAttribute(FailFast = true, RuleSet = "new")""", text);
    }

    [Fact]
    public async Task Withholds_a_route_edit_when_a_sync_request_only_has_async_rules()
    {
        using var workspace = new AdhocWorkspace();
        var input = Open(workspace, """
            using ZenValidation;
            using Zendiator;
            using System.Threading.Tasks;
            public record Input(int Id) : ISyncRequest<int>;
            [ZenValidator] public partial class Rules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) =>
                    r.For(x => x.Id).MustAsync((_, n, ct) => new ValueTask<bool>(n > 0));
            }
            """);
        Assert.Empty(await Actions(input, "ZVAL2002"));
    }

    [Fact]
    public async Task Migrates_the_guide_validator_and_keeps_the_rejection_code()
    {
        await Apply("""
            using FluentValidation;
            public sealed record Line(string Name, int Quantity);
            public sealed class LineValidator : AbstractValidator<Line>
            {
                public LineValidator()
                {
                    RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(32);
                    RuleFor(rules => rules.Quantity).GreaterThan(0).WithErrorCode("POSITIVE").WithMessage("{PropertyName} > {ComparisonValue}");
                }
            }
            """, "ZVAL3001", """
                LineValidator.IsValid(new Line("Note", 1)) && !LineValidator.IsValid(new Line("X", 1))
                && !LineValidator.IsValid(new Line(new string('x', 33), 1))
                && LineValidator.Validate(new Line("OK", 0))[0].ErrorCode == "POSITIVE"
                && LineValidator.Validate(new Line("OK", 0))[0].Message == "Quantity > 0"
                """);
    }

    [Theory]
    [InlineData("if (true) RuleFor(x => x.Name).NotEmpty();")]
    [InlineData("RuleFor(x => x.Name).NotEmpty().Must(s => s != \"x\");")]
    [InlineData("RuleFor(x => x.Name).NotEmpty().WithMessage(x => x.Name);")]
    [InlineData("RuleFor(x => x.Name).NotEmpty().EmailAddress();")]
    [InlineData("RuleFor(x => x.Name).NotEmpty().WithMessage(\"Rejected {PropertyValue}\");")]
    [InlineData("RuleFor(x => x.Name).NotEmpty().WithMessage(\"Minimum {MinLength}\");")]
    public async Task Does_not_migrate_part_of_a_constructor(string unsupported)
    {
        using var workspace = new AdhocWorkspace();
        var input = Open(workspace, $$"""
            using FluentValidation;
            public record Line(string Name);
            public sealed class Rules : AbstractValidator<Line>
            {
                public Rules()
                {
                    RuleFor(x => x.Name).MaximumLength(10);
                    {{unsupported}}
                }
            }
            """);
        var (compilation, diagnostics) = await Inspect(input);
        Assert.Empty(compilation.GetDiagnostics(Token).Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain(diagnostics, d => d.Id == "ZVAL3001");
    }
}
