using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ZenValidation.Zendiator.Analyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ZendiatorRouteValidationAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Missing = new("ZVAL2001", "Missing validator",
        "Add a [ZenValidator] for '{0}' in this compilation or a referenced assembly", "ZenValidation", DiagnosticSeverity.Error, true, customTags: WellKnownDiagnosticTags.CompilationEnd);
    private static readonly DiagnosticDescriptor Unwired = new("ZVAL2002", "Unused route validator",
        "Wire the validator for '{0}' with a validation attribute or a marker and ZenValidationModule", "ZenValidation", DiagnosticSeverity.Warning, true, customTags: WellKnownDiagnosticTags.CompilationEnd);
    private static readonly DiagnosticDescriptor WrongMode = new("ZVAL2003", "Incompatible validation mode",
        "Choose a validation attribute compatible with the validator and dispatch mode of '{0}'", "ZenValidation", DiagnosticSeverity.Error, true, customTags: WellKnownDiagnosticTags.CompilationEnd);
    private static readonly DiagnosticDescriptor NotUnion = new("ZVAL2004", "Validation needs a response union",
        "Use a response union or a throwing validation attribute for '{0}'", "ZenValidation", DiagnosticSeverity.Error, true, customTags: WellKnownDiagnosticTags.CompilationEnd);
    private static readonly DiagnosticDescriptor Mutable = new("ZVAL2005", "Mutable shared message",
        "Use an init-only or read-only property for '{0}' so a handler cannot change the validated message", "ZenValidation", DiagnosticSeverity.Warning, true, customTags: WellKnownDiagnosticTags.CompilationEnd);
    private static readonly DiagnosticDescriptor Duplicate = new("ZVAL2006", "Duplicate validation boundaries",
        "Choose one validation boundary for '{0}' to avoid validating the same payload twice", "ZenValidation", DiagnosticSeverity.Warning, true, customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [Missing, Unwired, WrongMode, NotUnion, Mutable, Duplicate];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("ZenValidation.Zendiator.ValidateAttribute") is null)
                return;
            var audit = new Audit();
            start.RegisterSymbolAction(audit.ReadType, SymbolKind.NamedType);
            start.RegisterSymbolAction(audit.ReadHandler, SymbolKind.Method);
            start.RegisterSyntaxNodeAction(audit.ReadUse, SyntaxKind.GenericName, SyntaxKind.InvocationExpression);
            start.RegisterCompilationEndAction(audit.Report);
        });
    }

    [Flags]
    private enum Mode
    {
        None = 0,
        Sync = 1,
        Async = 2,
        Multiple = 4
    }

    private sealed class Audit
    {
        private readonly ConcurrentDictionary<INamedTypeSymbol, Location> _messages = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, Mode> _validators = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, Mode> _handlers = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, Location> _endpoints = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, Location> _topics = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, bool> _syncPublishers = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, Location> _decorated = new(SymbolEqualityComparer.Default);
        private readonly ConcurrentDictionary<INamedTypeSymbol, bool> _handlerValidation = new(SymbolEqualityComparer.Default);
        private bool _module;
        private bool _bridge;

        private static bool Has(ISymbol type, string name) => type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == name);

        public void ReadType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
                return;
            if (IsValidator(type))
            {
                AddValidator(type, context.Compilation, context.CancellationToken);
                return;
            }

            foreach (var contract in type.AllInterfaces)
            {
                if (contract.ContainingNamespace.ToDisplayString() != "Zendiator")
                    continue;
                if (contract.Name is "IRequest" or "ISyncRequest" or "IStreamRequest" or "INotification")
                    _messages.TryAdd(type, type.Locations[0]);
                if (contract.Arity > 0 && contract.TypeArguments[0] is INamedTypeSymbol target &&
                    contract.Name is "ISyncRequestHandler" or "IRequestHandler" or "IStreamHandler" or "IStreamSourceHandler" or "INotificationHandler" or "ISyncNotificationHandler"
                    && Has(type, "Zendiator.HandlerAttribute"))
                    Handler(target, type, contract.Name.StartsWith("ISync", StringComparison.Ordinal) ? Mode.Sync : Mode.Async);
            }
        }

        public void ReadHandler(SymbolAnalysisContext context)
        {
            if (context.Symbol is not IMethodSymbol { IsStatic: true, Parameters.Length: > 0 } method ||
                !Has(method, "Zendiator.HandlerAttribute") || method.Parameters[0].Type is not INamedTypeSymbol message)
                return;
            Handler(message, method, method.ReturnType.Name is "Task" or "ValueTask" or "IAsyncEnumerable" ? Mode.Async : Mode.Sync);
        }

        private void Handler(INamedTypeSymbol message, ISymbol handler, Mode mode)
        {
            _messages.TryAdd(message, handler.Locations[0]);
            _handlers.AddOrUpdate(message, mode, (_, existing) => existing | mode);
            if (handler.GetAttributes().Any(a => a.AttributeClass?.BaseType?.ToDisplayString() == "ZenValidation.Zendiator.ValidationSettingsAttribute"))
                _handlerValidation.TryAdd(message, true);
        }

        public void ReadUse(SyntaxNodeAnalysisContext context)
        {
            var name = context.Node switch
            {
                GenericNameSyntax publisherName when publisherName.Identifier.ValueText == "ISyncPublisher" => publisherName,
                InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => access.Name,
                InvocationExpressionSyntax { Expression: SimpleNameSyntax direct } => direct,
                _ => null
            };
            if (name == null)
                return;
            var id = name.Identifier.ValueText;
            if (id == "ISyncPublisher" &&
                context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is INamedTypeSymbol publisher &&
                publisher.ContainingNamespace.ToDisplayString() == "Zendiator.PubSub" &&
                publisher.TypeArguments.LastOrDefault() is INamedTypeSymbol published)
            {
                _syncPublishers.TryAdd(published, true);
                _messages.TryAdd(published, name.GetLocation());
                return;
            }

            if (id is not ("WithZenValidation" or "AddModule" or "UsePubSub" or "PublishValidatedAsync" or "TryPublish") &&
                !id.StartsWith("AddValidated", StringComparison.Ordinal))
                return;
            if (context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol is not IMethodSymbol method)
                return;
            var owner = method.ContainingType.ToDisplayString();
            if (id == "UsePubSub" && owner == "Zendiator.ZendiatorConfiguration")
                _bridge = true;
            if (method.TypeArguments.LastOrDefault() is not INamedTypeSymbol message)
                return;
            if (id == "AddModule" && owner == "Zendiator.ZendiatorConfiguration" &&
                message.ToDisplayString() == "ZenValidation.Zendiator.ZenValidationModule")
                _module = true;
            if (id == "WithZenValidation" && owner == "ZenValidation.AspNetCore.ZenValidationEndpointConventionExtensions")
                _endpoints.TryAdd(message, name.GetLocation());
            if (owner is "ZenValidation.Zendiator.PubSub.ZenValidatedPubSubServiceCollectionExtensions" or
                "ZenValidation.Zendiator.PubSub.ZenPubSubPublisherExtensions")
            {
                _messages.TryAdd(message, name.GetLocation());
                _topics.TryAdd(message, name.GetLocation());
                if (id.StartsWith("AddValidated", StringComparison.Ordinal))
                    _decorated.TryAdd(message, name.GetLocation());
            }
        }

        private static bool IsValidator(INamedTypeSymbol type) =>
            type.BaseType is { Name: "Validator", Arity: 1 } parent && parent.ContainingNamespace.ToDisplayString() == "ZenValidation" &&
            Has(type, "ZenValidation.ZenValidatorAttribute");

        private void AddValidator(INamedTypeSymbol type, Compilation compilation, CancellationToken token)
        {
            if (type.BaseType!.TypeArguments[0] is not INamedTypeSymbol model)
                return;
            var mode = IsAsync(type, compilation, new HashSet<ISymbol>(SymbolEqualityComparer.Default), token) ? Mode.Async : Mode.Sync;
            _validators.AddOrUpdate(model, mode, (_, existing) => existing | mode | Mode.Multiple);
        }

        private static bool IsAsync(INamedTypeSymbol type, Compilation compilation, HashSet<ISymbol> visited, CancellationToken token)
        {
            if (!visited.Add(type))
                return false;
            if (compilation.GetMetadataReference(type.ContainingAssembly) is CompilationReference reference)
                compilation = reference.Compilation;
            if (type.DeclaringSyntaxReferences.IsEmpty)
                return type.AllInterfaces.Any(i => i.Name == "IAsyncValidator" && i.ContainingNamespace.ToDisplayString() == "ZenValidation");
            foreach (var member in type.GetMembers("DefineRules"))
            {
                foreach (var syntax in member.DeclaringSyntaxReferences)
                {
                    var model = compilation.GetSemanticModel(syntax.SyntaxTree);
                    foreach (var call in syntax.GetSyntax(token).DescendantNodes().OfType<InvocationExpressionSyntax>())
                    {
                        if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "MustAsync" or "SetValidator" }
                            || model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol rule ||
                            rule.ContainingNamespace.ToDisplayString() != "ZenValidation")
                            continue;
                        if (rule.Name == "MustAsync" || rule.TypeArguments.FirstOrDefault() is INamedTypeSymbol child &&
                            IsAsync(child, compilation, visited, token))
                            return true;
                    }
                }
            }

            return false;
        }

        private void ReadReferences(CompilationAnalysisContext context)
        {
            foreach (var assembly in context.Compilation.SourceModule.ReferencedAssemblySymbols)
            {
                if (!assembly.Modules.Any(m => m.ReferencedAssemblySymbols.Any(a => a.Name == "ZenValidation.Abstractions")))
                    continue;
                Find(assembly.GlobalNamespace);
            }

            void Find(INamespaceOrTypeSymbol scope)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                foreach (var type in scope.GetTypeMembers())
                {
                    if (IsValidator(type))
                        AddValidator(type, context.Compilation, context.CancellationToken);
                    Find(type);
                }
                if (scope is INamespaceSymbol ns)
                    foreach (var child in ns.GetNamespaceMembers())
                        Find(child);
            }
        }

        public void Report(CompilationAnalysisContext context)
        {
            if (_messages.IsEmpty)
                return;
            if (_messages.Keys.Any(type => !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, context.Compilation.Assembly)))
                ReadReferences(context);
            foreach (var pair in _messages)
            {
                var message = pair.Key;
                var location = message.Locations.FirstOrDefault(l => l.SourceTree is { } tree && context.Compilation.ContainsSyntaxTree(tree)) ?? pair.Value;
                var mode = Mode.None;
                var union = false;
                foreach (var attribute in message.GetAttributes())
                {
                    if (attribute.AttributeClass?.ContainingNamespace.ToDisplayString() != "ZenValidation.Zendiator")
                        continue;
                    var name = attribute.AttributeClass.Name;
                    if (name is "ValidateAttribute" or "ValidateOrThrowAttribute" or "ValidateInlineAttribute")
                        mode |= Mode.Sync;
                    if (name is "ValidateAsyncAttribute" or "ValidateAsyncOrThrowAttribute")
                        mode |= Mode.Async;
                    if (name is "ValidateAttribute" or "ValidateInlineAttribute" or "ValidateAsyncAttribute")
                        union = true;
                }
                var markerUnion = message.AllInterfaces.Any(i => i.ToDisplayString() == "ZenValidation.Zendiator.IValidated");
                var marker = markerUnion || message.AllInterfaces.Any(i => i.ToDisplayString() == "ZenValidation.Zendiator.IValidatedOrThrow");
                if (mode == Mode.None && marker && _module)
                {
                    mode = Mode.Sync;
                    union = markerUnion;
                }

                var contracts = message.AllInterfaces.Where(i => i.ContainingNamespace.ToDisplayString() == "Zendiator").ToArray();
                var notification = contracts.Any(i => i.Name == "INotification");
                var multi = contracts.Any(i => i.Name is "ISyncMultiRequest" or "IMultiRequest");
                var stream = contracts.Any(i => i.Name == "IStreamRequest");
                var syncRoute = contracts.Any(i => i.Name == "ISyncRequest") ||
                    notification && _handlers.TryGetValue(message, out var kinds) && kinds == Mode.Sync ||
                    _syncPublishers.ContainsKey(message);
                var topic = _topics.ContainsKey(message);
                var known = _validators.TryGetValue(message, out var available);
                if (!known && (mode != Mode.None || marker))
                    Issue(Missing);
                if (known && mode == Mode.None && !topic &&
                    SymbolEqualityComparer.Default.Equals(message.ContainingAssembly, context.Compilation.Assembly) && contracts.Any(i => i.Name is "IRequest" or "ISyncRequest" or "INotification" or "IStreamRequest"))
                    Issue(Unwired);
                if ((known && (mode & available) != mode) || (mode & Mode.Async) != 0 && syncRoute)
                    Issue(WrongMode);
                if (union && (notification || stream || !contracts.Any(IsUnionRequest)))
                    Issue(NotUnion);
                if ((mode != Mode.None || topic) && (multi || notification || topic))
                {
                    foreach (var property in message.GetMembers().OfType<IPropertySymbol>())
                    {
                        if (!property.IsStatic && property.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false })
                            context.ReportDiagnostic(Diagnostic.Create(Mutable, property.Locations.FirstOrDefault(l => l.SourceTree is { } tree && context.Compilation.ContainsSyntaxTree(tree)) ?? location,
                                message.Name + "." + property.Name));
                    }
                }
                if (mode != Mode.None && notification && _bridge && _decorated.TryGetValue(message, out var decoration))
                    context.ReportDiagnostic(Diagnostic.Create(Duplicate, decoration, message.Name));
                if (mode != Mode.None && _endpoints.TryGetValue(message, out var endpoint))
                    context.ReportDiagnostic(Diagnostic.Create(Duplicate, endpoint, message.Name));

                void Issue(DiagnosticDescriptor rule)
                {
                    var properties = (rule == Unwired || rule == WrongMode) && SuggestAttribute() is { } suggestion
                        ? ImmutableDictionary<string, string?>.Empty.Add("ValidationAttribute", suggestion)
                        : null;
                    context.ReportDiagnostic(Diagnostic.Create(rule, location, properties, message.Name));
                }

                string? SuggestAttribute()
                {
                    if (topic || marker || multi || _endpoints.ContainsKey(message) || _handlerValidation.ContainsKey(message) ||
                        !SymbolEqualityComparer.Default.Equals(message.ContainingAssembly, context.Compilation.Assembly) ||
                        available is not (Mode.Sync or Mode.Async) || syncRoute && available == Mode.Async)
                        return null;

                    var routes = contracts.Where(i => i is { Name: "IRequest", Arity: 1 } ||
                        i.Name is "ISyncRequest" or "INotification" or "IStreamRequest").ToArray();
                    if (routes.Length != 1)
                        return null;
                    var route = routes[0];
                    if (!IsUnionRequest(route) || mode != Mode.None && !union)
                        return union ? null : available == Mode.Sync ? "ValidateOrThrowAttribute" : "ValidateAsyncOrThrowAttribute";
                    var response = (INamedTypeSymbol)route.TypeArguments[0];
                    if (response.OriginalDefinition.ToDisplayString() == "ZenValidation.Zendiator.Validated<TValue>")
                        return available == Mode.Sync ? "ValidateInlineAttribute" : null;
                    if (!response.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public &&
                        c.Parameters.Length == 1 && c.Parameters[0].Type.ToDisplayString() == "ZenValidation.Zendiator.ValidationFailed"))
                        return null;
                    return available == Mode.Sync ? "ValidateAttribute" : "ValidateAsyncAttribute";
                }
            }
        }

        private static bool IsUnionRequest(INamedTypeSymbol contract) =>
            contract is { Name: "IRequest" or "ISyncRequest", Arity: 1 } &&
            contract.TypeArguments[0] is INamedTypeSymbol result &&
            (Has(result, "System.Runtime.CompilerServices.UnionAttribute") ||
             result.DeclaringSyntaxReferences.Any(s => s.GetSyntax() is TypeDeclarationSyntax { Keyword.ValueText: "union" }));
    }
}
