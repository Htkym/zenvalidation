using System.Collections.Generic;
using System.Linq;

namespace ZenValidation.SourceGenerator;

internal sealed record ValidatorSnapshot(
    string Name, string Model, string? Key, string Namespace, string ClassName,
    EquatableArray<string> Enclosing, EquatableArray<string> Usings, EquatableArray<string> Parameters,
    EquatableArray<string> Members, EquatableArray<string?> JsonNames, EquatableArray<string> Helpers,
    EquatableArray<GroupModel> Groups, EquatableArray<RuleModel> Rules, int ChildCount, bool Async, bool Full, bool ReferenceModel)
{
    public bool Static => Parameters.Count == 0;

    public static ValidatorSnapshot Create(ValidatorDefinition d, bool referenceModel)
    {
        var rules = new EquatableArray<RuleModel>(d.Rules.Select(r => new RuleModel(r.Id, r.Name, r.Condition, r.SkipNull, r.Code, r.Message,
            r.Dynamic, r.Severity, r.Group.Root, r.Group.Member, r.Group.Path, r.Group.Indices.Length, new(r.Constraints))));

        GroupModel GroupSnapshot(Group g) => new(g.Value, g.ValueExpression, g.Path, g.Root, g.Stop, g.RuleSet, new(g.Indices),
            new(g.Conditions), new(g.Reads.OrderBy(i => i)), new(g.Steps.Select(s => new StepModel(
                s.Rule == null ? null : rules[s.Rule.Id],
                s.Loop is { } loop ? new LoopModel(loop.Index, loop.Kind, loop.Guard, loop.Type, loop.Element, new(loop.Groups.Select(GroupSnapshot))) : null,
                s.Child, s.Guard))));

        return new(d.Name, d.Model, d.Key, d.Namespace, d.ClassName, new(d.Enclosing), new(d.Usings), new(d.Parameters),
            new(d.Members), new(d.Members.Select(m => d.JsonNames.TryGetValue(m, out var key) ? key : null)), new(d.Helpers),
            new(d.Groups.Select(GroupSnapshot)), rules, d.Children.Count, d.Async, d.Full, referenceModel);
    }
}

internal sealed record GroupModel(string Value, string ValueExpression, string Path, int Root, bool Stop, string? RuleSet,
    EquatableArray<string> Indices, EquatableArray<string> Conditions, EquatableArray<int> Reads, EquatableArray<StepModel> Steps);
internal sealed record StepModel(RuleModel? Rule, LoopModel? Loop, Child? Child, string? Guard);
internal sealed record LoopModel(string Index, string Kind, bool Guard, string Type, string Element, EquatableArray<GroupModel> Groups);
internal sealed record RuleModel(int Id, string Name, string Condition, bool SkipNull, string Code, string Message, string? Dynamic, int Severity,
    int Root, string Member, string Path, int Arity, EquatableArray<KeyValuePair<string, string>> Constraints)
{
    public bool Async => Name == "MustAsync";
    public bool RequiresValue => Name is "NotNull" or "NotEmpty";
    public string Test(string value, bool nonNull) => SkipNull && !nonNull ? $"{value} is not null && {Condition}" : Condition;
}
