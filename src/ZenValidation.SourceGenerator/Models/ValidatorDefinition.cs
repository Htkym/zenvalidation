using System.Collections.Generic;
using System.Linq;

namespace ZenValidation.SourceGenerator;

internal sealed class ValidatorDefinition(string name, string model, string? key)
{
    public string Name { get; } = name;
    public string Model => model;
    public string? Key => key;
    public string Namespace = "", ClassName = "";
    public readonly List<string> Enclosing = [], Usings = [], Parameters = [], Members = [], Helpers = [];
    public readonly Dictionary<string, string> JsonNames = [];
    public readonly List<Group> Groups = [];
    public readonly List<Rule> Rules = [];
    public readonly List<Child> Children = [];
    public bool Static => Parameters.Count == 0;
    public bool Async => Rules.Any(r => r.Async) || Children.Any(c => c.Async);
    public bool Full;
}

internal sealed class Group(int number, string instance, string[] indices, bool stop, string? ruleSet)
{
    public string Value => "v" + number;
    public string Instance => instance;
    public string[] Indices => indices;
    public bool Stop = stop;
    public string? RuleSet => ruleSet;
    public string Path = "", Member = "", DisplayName = "", ValueExpression = "";
    public int Root;
    public readonly List<string> Conditions = [];
    public readonly HashSet<int> Reads = [];
    public readonly List<Step> Steps = [];
}

internal sealed record Step(Rule? Rule = null, Loop? Loop = null, Child? Child = null, string? Guard = null);
internal sealed record Loop(string Index, string Kind, bool Guard, string Type, string Element)
{
    public List<Group> Groups { get; } = [];
}

internal sealed record Child(string Type, string Receiver, bool Async, int Id, bool Nullable);
internal sealed class Rule(int id, Group group, string name, string condition, string message)
{
    public int Id => id;
    public Group Group => group;
    public string Name { get; } = name;
    public string Condition => condition;
    public bool SkipNull;
    public string Code = name;
    public string Message = message;
    public string? Dynamic;
    public int Severity;
    public bool Async => Name == "MustAsync";
    public readonly Dictionary<string, string> Constraints = [];
}
