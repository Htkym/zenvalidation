using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;
using ZenValidation.Zendiator.Analyzer;
using ZenValidation.Zendiator.PubSub;
using global::Zendiator.PubSub;

namespace ZenValidation.Zendiator.Tests;

public sealed class RouteAnalyzerTests
{
    private static readonly MetadataReference[] References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Where(p => Path.GetFileNameWithoutExtension(p) is
            "System.Private.CoreLib" or "System.Runtime" or "System.Threading" or "System.Threading.Tasks" or
            "Microsoft.Extensions.DependencyInjection.Abstractions" or "ZenValidation.Abstractions" or "ZenValidation.Zendiator" or "Zendiator.Abstractions" or "Zendiator")
        .Select(p => MetadataReference.CreateFromFile(p)).ToArray();

    private static CSharpCompilation Compile(string assembly, string source, params MetadataReference[] references)
    {
        var tree = CSharpSyntaxTree.ParseText("""
            using System.Threading;
            using System.Threading.Tasks;
            using ZenValidation;
            using ZenValidation.Zendiator;
            using Zendiator;

            """ + source, path: assembly + ".cs");
        var result = CSharpCompilation.Create(assembly, [tree], [.. References, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(result.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        return result;
    }

    private static async Task<Diagnostic[]> Audit(CSharpCompilation compilation)
    {
        var analysis = compilation.WithAnalyzers([new ZendiatorRouteValidationAnalyzer()]);
        return (await analysis.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken)).OrderBy(d => d.Id).ToArray();
    }

    [Fact]
    public async Task Checks_missing_unwired_async_union_and_mutability_in_the_input_compilation()
    {
        var diagnostics = await Audit(Compile("BadRoutes", """
            [ValidateOrThrow] public record Missing(int Number) : IRequest<int>;
            public record Unused(int Number) : IStreamRequest<int>;
            [ValidateOrThrow] public record AsyncOnly(int Number) : IRequest<int>;
            [Validate] public record BadUnion(int Number) : IRequest<int>;
            [ValidateOrThrow] public class Shared : ISyncMultiRequest<int>
            {
                public int Number { get; set; }
                public int Id { get; init; }
            }
            [ZenValidator] public partial class UnusedRules : Validator<Unused>
            {
                protected override void DefineRules(RuleBuilder<Unused> r) => r.For(x => x.Number).GreaterThan(0);
            }
            [ZenValidator] public partial class AsyncRules : Validator<AsyncOnly>
            {
                protected override void DefineRules(RuleBuilder<AsyncOnly> r) =>
                    r.For(x => x.Number).MustAsync((_, n, ct) => new ValueTask<bool>(n > 0));
            }
            [ZenValidator] public partial class SyncRules : Validator<BadUnion>
            {
                protected override void DefineRules(RuleBuilder<BadUnion> r) => r.For(x => x.Number).GreaterThan(0);
            }
            [ZenValidator] public partial class SharedRules : Validator<Shared>
            {
                protected override void DefineRules(RuleBuilder<Shared> r) => r.For(x => x.Number).GreaterThan(0);
            }
            """));
        Assert.Equal(["ZVAL2001", "ZVAL2002", "ZVAL2003", "ZVAL2004", "ZVAL2005"], diagnostics.Select(d => d.Id));
        Assert.Equal([DiagnosticSeverity.Error, DiagnosticSeverity.Warning, DiagnosticSeverity.Error,
            DiagnosticSeverity.Error, DiagnosticSeverity.Warning], diagnostics.Select(d => d.Severity));
        Assert.All(diagnostics, d => Assert.True(d.Location.IsInSource));
        Assert.Contains("Shared.Number", diagnostics[^1].GetMessage());
        Assert.Equal("ValidateOrThrowAttribute", diagnostics[1].Properties["ValidationAttribute"]);
        Assert.Equal("ValidateAsyncOrThrowAttribute", diagnostics[2].Properties["ValidationAttribute"]);
    }

    [Fact]
    public async Task Follows_async_child_rules_and_rejects_async_validation_on_a_sync_only_notification()
    {
        var diagnostics = await Audit(Compile("AsyncRoutes", """
            public record Child(int Id);
            [ValidateOrThrow] public record Parent(Child Item) : IRequest;
            [ValidateAsyncOrThrow] public record Notice(int Id) : INotification;
            [Handler] public sealed class Listener : ISyncNotificationHandler<Notice>
            {
                public void Handle(in Notice notification, CancellationToken cancellationToken) { }
            }
            [ZenValidator] public partial class ChildRules : Validator<Child>
            {
                protected override void DefineRules(RuleBuilder<Child> r) =>
                    r.For(x => x.Id).MustAsync((_, n, ct) => new ValueTask<bool>(n > 0));
            }
            [ZenValidator] public partial class ParentRules : Validator<Parent>
            {
                protected override void DefineRules(RuleBuilder<Parent> r) => r.For(x => x.Item).SetValidator<ChildRules>();
            }
            [ZenValidator] public partial class NoticeRules : Validator<Notice>
            {
                protected override void DefineRules(RuleBuilder<Notice> r) =>
                    r.For(x => x.Id).MustAsync((_, n, ct) => new ValueTask<bool>(n > 0));
            }
            """));
        Assert.Equal(["ZVAL2003", "ZVAL2003"], diagnostics.Select(d => d.Id));
        var parent = Assert.Single(diagnostics, d => d.GetMessage().Contains("Parent"));
        Assert.Equal("ValidateAsyncOrThrowAttribute", parent.Properties["ValidationAttribute"]);
        var notice = Assert.Single(diagnostics, d => d.GetMessage().Contains("Notice"));
        Assert.False(notice.Properties.ContainsKey("ValidationAttribute"));
    }

    [Fact]
    public async Task Finds_validators_in_referenced_assemblies_without_generator_output()
    {
        var contracts = Compile("Contracts", """
            [ValidateOrThrow] public record External(int Number) : IRequest<int>;
            """).ToMetadataReference();
        var validators = Compile("Rules", """
            [ZenValidator] public partial class ExternalRules : Validator<External>
            {
                protected override void DefineRules(RuleBuilder<External> r) => r.For(x => x.Number).GreaterThan(0);
            }
            """, contracts).ToMetadataReference();
        const string handler = """
            [Handler] public sealed class Process : IRequestHandler<External, int>
            {
                public ValueTask<int> HandleAsync(External message, CancellationToken token) => new(message.Number);
            }
            """;
        var missing = Assert.Single(await Audit(Compile("Host", handler, contracts)));
        Assert.True(missing.Id == "ZVAL2001", missing.ToString());
        Assert.Empty(await Audit(Compile("Host", handler, contracts, validators)));
    }

    [Fact]
    public async Task Detects_sync_publication_and_duplicate_bridged_topics()
    {
        var diagnostics = await Audit(Compile("TopicRoutes", """
            using Microsoft.Extensions.DependencyInjection;
            using Zendiator.PubSub;
            using ZenValidation.Zendiator.PubSub;
            [ValidateAsyncOrThrow] public record Notice(int Id) : INotification;
            public sealed class Consumer
            {
                public ISyncPublisher<Notice> Publisher { get; init; }
                public void Register(IServiceCollection services, ZendiatorConfiguration configuration)
                {
                    configuration.UsePubSub();
                    services.AddValidatedTopic<Notice>();
                }
            }
            [ZenValidator] public partial class NoticeRules : Validator<Notice>
            {
                protected override void DefineRules(RuleBuilder<Notice> r) =>
                    r.For(x => x.Id).MustAsync((_, n, ct) => new ValueTask<bool>(n > 0));
            }
            """, MetadataReference.CreateFromFile(typeof(ISyncPublisher<>).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(ZenPubSubPublisherExtensions).Assembly.Location)));
        Assert.Equal(["ZVAL2003", "ZVAL2006"], diagnostics.Select(d => d.Id));
    }

    [Fact]
    public async Task Flags_only_the_ZenValidation_endpoint_extension_on_an_already_validated_message()
    {
        var diagnostics = await Audit(Compile("Web", """
            using ZenValidation.AspNetCore;
            [ValidateOrThrow] public record Input(int Number) : IRequest;
            [ZenValidator] public partial class InputRules : Validator<Input>
            {
                protected override void DefineRules(RuleBuilder<Input> r) => r.For(x => x.Number).GreaterThan(0);
            }
            public static class Routes
            {
                public static void Map() => new object().WithZenValidation<Input>();
            }
            namespace ZenValidation.AspNetCore
            {
                public static class ZenValidationEndpointConventionExtensions
                {
                    public static void WithZenValidation<T>(this object endpoint) { }
                }
            }
            """));
        Assert.Equal("ZVAL2006", Assert.Single(diagnostics).Id);
    }
}
