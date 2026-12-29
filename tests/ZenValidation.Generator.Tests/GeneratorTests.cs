using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ZenValidation.SourceGenerator;

namespace ZenValidation.Generator.Tests;

public class GeneratorTests(ITestOutputHelper output)
{
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "System.Linq.dll"
                or "System.Collections.dll" or "System.Text.RegularExpressions.dll" or "ZenValidation.Abstractions.dll"
                or "ZenValidation.dll").Select(p => MetadataReference.CreateFromFile(p)).ToArray();

    private static CSharpCompilation Compile(string body, string extra = "", string modifier = "partial") =>
        CSharpCompilation.Create("Consumer", new[] { CSharpSyntaxTree.ParseText($$"""
            using ZenValidation;
            using System.Threading.Tasks;
            public record Model(string Code, int Number, Model Child);
            [ZenValidator]
            public {{modifier}} class Sample : Validator<Model>
            {
                protected override void DefineRules(RuleBuilder<Model> rules) { {{body}} }
                private static bool Verify(Model model) => model.Number == 1;
                {{extra}}
            }
            """, path: "Sample.cs") }, References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    [Theory]
    [InlineData(1, "rules.For(m => m.Code).NotEmpty();")]
    [InlineData(2, "if (true) rules.For(m => m.Code).NotEmpty();")]
    [InlineData(2, "var r = rules.For(m => m.Code); r.NotEmpty();")]
    [InlineData(2, "for (;;) { rules.For(m => m.Code).NotEmpty(); }")]
    [InlineData(2, "rules.ToString();")]
    [InlineData(2, "rules.For(m => m.Code).When(m => true, ApplyConditionTo.CurrentValidator).NotEmpty();")]
    [InlineData(2, "rules.For(m => m.Number).IsEnumName<System.DayOfWeek>();")]
    [InlineData(2, "rules.For(m => m.Code).NotEmpty().WithName(Title);", "private static string Title => \"Code\";")]
    [InlineData(5, "rules.For(m => m.Code).MinimumLength(-1);")]
    [InlineData(3, "rules.For(m => m.Number + 1).GreaterThan(0);")]
    [InlineData(4, "rules.For(m => m.Code).Matches(\"[\");")]
    [InlineData(5, "rules.For(m => m.Code).Length(3, 2);")]
    [InlineData(5, "rules.For(m => m.Number).InclusiveBetween(42, -1);")]
    [InlineData(5, "rules.For(m => m.Number).PrecisionScale(2, 3);")]
    [InlineData(6, "rules.For(m => m.Code).MustAsync((m, c, t) => new ValueTask<bool>(true));", "public static void Run(Model m) => Sample.Validate(m);")]
    [InlineData(6, "rules.For(m => m.Code).MustAsync((m, c, t) => new ValueTask<bool>(true));", "public IValidator<Model> Sync => (IValidator<Model>)this;")]
    [InlineData(7, "rules.For(m => m.Child).SetValidator<Sample>();")]
    [InlineData(8, "rules.For(m => m.Number).SetValidator<Sample>();")]
    [InlineData(9, "rules.For(m => m.Number).LessThan(m => m.Number);")]
    [InlineData(10, "rules.For(m => m.Code).Matches(\"[0-9]\");")]
    [InlineData(11, "rules.For(m => m.Code).NotEmpty();", "public Sample() {} public Sample(int n) {}")]
    [InlineData(12, "rules.For(m => m.Code).Must((in Model m, string v) => Verify(m));")]
    [InlineData(12, "rules.For(m => m.Code).NotEmpty().When(Test);", "private static bool Test(in Model model) => model.Number != 0;")]
    public void DiagnosesRuleAtSource(int number, string body, string extra = "")
    {
        var compilation = Compile(body, extra, number == 1 ? "" : "partial");
        var result = CSharpGeneratorDriver.Create(new ZenValidationGenerator()).RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal($"ZVAL{number:D4}", diagnostic.Id);
        Assert.Equal("Sample.cs", diagnostic.Location.GetLineSpan().Path);
        Assert.Equal(number is 7 or 9 or 12 ? DiagnosticSeverity.Warning :
            number == 10 ? DiagnosticSeverity.Info : DiagnosticSeverity.Error, diagnostic.Severity);
        if (diagnostic.Severity == DiagnosticSeverity.Error && number != 6)
            Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith("Sample.g.cs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("NotNull", "Continue")]
    [InlineData("NotEmpty", "Stop")]
    public void OnlyOmitNullChecksAfterAnUnconditionalExit(string required, string cascade)
    {
        var compilation = Compile($$"""
            rules.For(m => m.Code).{{required}}().MinLength(2).MaxLength(5).Length(2, 5).Matches("X").Cascade(CascadeMode.{{cascade}});
            """);
        var trees = CSharpGeneratorDriver.Create(new ZenValidationGenerator())
            .RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult().GeneratedTrees;
        var methods = trees.SelectMany(t => t.GetRoot(TestContext.Current.CancellationToken).DescendantNodes())
            .OfType<MethodDeclarationSyntax>().Where(m => m.Body != null).ToArray();
        foreach (string name in new[] { "__IsValid", "__Validate", "ValidateFirst" })
        {
            var method = Assert.Single(methods, m => m.Identifier.ValueText == name);
            if (name.StartsWith("__", StringComparison.Ordinal))
                Assert.Single(method.ParameterList.Parameters);
            var guards = method.DescendantNodes().OfType<UnaryPatternSyntax>();
            Assert.Equal(name == "__Validate" && cascade == "Continue" ? 4 : 0, guards.Count());
        }
    }

    [Fact]
    public void EditorShowsDeclaredRulesAndHidesPlumbing()
    {
        var compilation = Compile("rules.For(m => m.Code).NotEmpty().MinimumLength(2);");
        CSharpGeneratorDriver.Create(new ZenValidationGenerator()).RunGeneratorsAndUpdateCompilation(compilation, out var generated,
            out _, TestContext.Current.CancellationToken);
        var validator = generated.GetTypeByMetadataName("Sample")!;
        var docs = Assert.Single(validator.GetMembers("Validate")).GetDocumentationCommentXml(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("<c>Code</c> (NotEmpty, MinLength)", docs);
        foreach (var name in new[] { "AppendErrors", "ValidateStatic", "ValidateTokensStatic", "GetAffectedMaskStatic", "IsValidStatic" })
        {
            var attributes = Assert.Single(validator.GetMembers(name)).GetAttributes();
            var hidden = Assert.Single(attributes, a => a.AttributeClass?.Name == "EditorBrowsableAttribute");
            Assert.Equal((int)System.ComponentModel.EditorBrowsableState.Never, hidden.ConstructorArguments[0].Value);
        }
    }

    [Fact]
    public void UnrelatedChangesReuseOutputAndDependentChangesInvalidateIt()
    {
        var compilation = Compile("rules.For(m => m.Code).NotEmpty();");
        var unrelated = CSharpSyntaxTree.ParseText("class Other {}", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.AddSyntaxTrees(unrelated);
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new ZenValidationGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        const int warmup = 6000;
        double[] sample = new double[401];
        for (int i = -warmup; i < sample.Length; i++)
        {
            var next = CSharpSyntaxTree.ParseText($"class Other{i + warmup} {{}}", cancellationToken: TestContext.Current.CancellationToken);
            compilation = compilation.ReplaceSyntaxTree(unrelated, next);
            unrelated = next;
            var start = Stopwatch.GetTimestamp();
            driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
            if (i == -warmup)
                output.WriteLine($"First unrelated edit {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F4} ms");
            if (i < 0)
                continue;
            sample[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var result = driver.GetRunResult();
            Assert.Empty(result.Diagnostics);
            Assert.Equal(IncrementalStepRunReason.Cached, result.Results.Single().TrackedSteps["ZenValidation.Emit"].Single().Outputs.Single().Reason);
        }
        foreach (var step in driver.GetRunResult().Results.Single().TrackedSteps)
            output.WriteLine($"{step.Key} {step.Value.Sum(s => s.ElapsedTime.TotalMilliseconds):F4} ms {step.Value[0].Outputs.FirstOrDefault().Reason}");
        Array.Sort(sample);
        output.WriteLine($"Unrelated edit ms median {sample[200]:F4}, IQR {sample[100]:F4}..{sample[300]:F4}");
        var changed = Compile("rules.For(m => m.Code).MaxLength(4);").SyntaxTrees.Single();
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(compilation.SyntaxTrees.First(), changed), TestContext.Current.CancellationToken);
        Assert.Contains(driver.GetRunResult().GeneratedTrees, t => t.ToString().Contains("MaxLength", StringComparison.Ordinal));
    }
}
