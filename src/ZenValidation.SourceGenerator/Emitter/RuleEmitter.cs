using System.Collections.Generic;
using System.Linq;

namespace ZenValidation.SourceGenerator;

internal sealed partial class ValidatorEmitter
{
    private enum Mode { Boolean, Sync, Preflight, Async, Full, Bits, FilteredBits, Tokens, First }

    private static bool Include(Step step, Mode mode)
    {
        if (mode is not (Mode.Preflight or Mode.Async)) return true;
        if (step.Loop != null) return step.Loop.Groups.Any(g => g.Steps.Any(s => Include(s, mode)));
        return (step.Rule?.Async ?? step.Child!.Async) == (mode == Mode.Async);
    }

    private void WriteGroups(List<Group> groups, Mode mode)
    {
        foreach (var g in groups)
        {
            var steps = g.Steps.Where(s => Include(s, mode)).ToArray();
            if (steps.Length == 0) continue;
            var conditions = new List<string>();
            if (g.Indices.Length == 0 && mode is Mode.Sync or Mode.Async or Mode.Preflight or Mode.FilteredBits) conditions.Add(Mask(g.Root, "mask"));
            if (g.Indices.Length == 0 && d.Key == null && d.Groups.Any(x => x.RuleSet != null))
                conditions.Add($"(ruleSet == {(g.RuleSet == null ? "null" : DslParser.Quote(g.RuleSet))} || ruleSet == \"*\")");
            if (g.Stop && mode == Mode.Async)
            {
                var sync = g.Steps.Where(s => s.Rule?.Async == false).Select(s => s.Rule!.Id).ToList();
                if (sync.Count > 0)
                    conditions.Add($"!buf.Failed(__base + {sync.Min()}, __base + {sync.Max()}{Indices(g)})");
            }
            conditions.AddRange(g.Conditions);
            if (conditions.Count != 0) Line($"if ({string.Join(" && ", conditions)})");
            Line("{");
            Line($"var {g.Value} = {g.ValueExpression};");
            var cascade = mode is not (Mode.Boolean or Mode.First) && g.Stop && steps.Length > 1;
            var count = mode switch { Mode.Bits or Mode.FilteredBits => "failures", Mode.Tokens or Mode.Full => "written", _ => "buf.Count" };
            if (cascade) Line($"var before{g.Value} = {count};");
            for (int i = 0; i < steps.Length; i++)
            {
                var step = steps[i];
                if (cascade && i > 0) Line($"if ({count} == before{g.Value}) {{");
                if (step.Loop != null) WriteLoop(g, step.Loop, mode);
                else if (step.Child != null) WriteChild(g, step.Child, mode);
                else WriteRule(g, step.Rule!, mode);
                if (cascade && i > 0) Line("}");
            }
            Line("}");
        }
    }

    private static string Indices(Group g) => string.Concat(g.Indices.Take(2).Select(index => ", " + index));

    private void WriteLoop(Group g, Loop loop, Mode mode)
    {
        var v = g.Value;
        var i = loop.Index;
        var item = "item" + i;
        if (loop.Kind == "Immutable") Line($"if (!{v}.IsDefaultOrEmpty) {{");
        else Line($"if ({v} is not null) {{");
        if (loop.Kind == "Enumerable")
        {
            Line($"int {i} = -1; foreach (var {item} in {v}) {{ ++{i};");
        }
        else
        {
            var count = loop.Kind == "Count" ? "Count" : "Length";
            Line($"for (int {i} = 0; {i} < {v}.{count}; {i}++) {{");
            Line($"var {item} = {v}[{i}];");
        }
        if (loop.Guard) Line($"if ({item} is null) continue;");
        WriteGroups(loop.Groups, mode);
        Line("} }");
    }

    private void WriteChild(Group g, Child child, Mode mode)
    {
        var v = g.Value;
        Line(child.Nullable ? $"if ({v} is not null) {{" : "{");
        var receiver = child.Receiver;
        var rs = d.Key != null || g.RuleSet != null ? "null" : "ruleSet";
        if (mode == Mode.Boolean) Line($"if (!{receiver}.IsValid(in {v}, {rs})) return false;");
        else if (mode == Mode.Sync)
        {
            Line("int offset = buf.Count;");
            Line($"{receiver}.AppendErrors(in {v}, ref buf, PropertyMask.All, {rs});");
            Line($"buf.Prefix(offset, __path{child.Id}{Indices(g)}); if (buf.ShouldStop) return;");
        }
        else
        {
            if (child.Async)
                Line($"var result = await (failFast ? {receiver}.ValidateFirstAsync({v}, cancellationToken, {rs}) : {receiver}.ValidateAsync({v}, cancellationToken, {rs})).ConfigureAwait(false);");
            else Line($"var result = failFast ? {receiver}.ValidateFirst(in {v}, {rs}) : {receiver}.Validate(in {v}, {rs});");
            Line($"foreach (var error in result) buf.AddChild(error, __path{child.Id}{Indices(g)});");
            Line("if (failFast && buf.Count != 0) return buf.ToResult();");
        }
        Line("}");
    }

    private void WriteRule(Group g, Rule rule, Mode mode)
    {
        var condition = rule.Condition;
        if (rule.Async)
        {
            Line("cancellationToken.ThrowIfCancellationRequested();");
            Line($"var pending{rule.Id} = {condition};");
            Line($"bool valid{rule.Id} = pending{rule.Id}.IsCompletedSuccessfully ? pending{rule.Id}.Result : await pending{rule.Id}.ConfigureAwait(false);");
            Line("cancellationToken.ThrowIfCancellationRequested();");
            condition = "!valid" + rule.Id;
        }
        Line($"if ({condition}) {{");
        if (mode == Mode.Boolean) Line("return false;");
        else if (mode is Mode.Bits or Mode.FilteredBits) Line($"failures |= 1UL << {rule.Id};");
        else if (mode == Mode.Full)
        {
            Line($"if (written++ == 0) first = new(__base + {rule.Id}{Indices(g)}); else {{");
            if (g.Indices.Length != 0 || d.Rules.Count > 16 || d.Rules.Take(rule.Id).Any(r => r.Group.Indices.Length != 0))
                Line("if (written - 2 == tokens.Length) tokens = ValidationBuffer.Grow(tokens, ref rented);");
            Line($"tokens[written - 2] = new(__base + {rule.Id}{Indices(g)}); }}");
        }
        else if (mode == Mode.First) Line($"return ValidationResult.FromToken(new ValidationToken(__base + {rule.Id}{Indices(g)}));");
        else if (mode == Mode.Tokens)
            Line($"if ((uint)written < (uint)destination.Length) destination[written] = new(__base + {rule.Id}{Indices(g)}); written++;");
        else
        {
            var deep = g.Indices.Length > 2 ? ", [" + string.Join(", ", g.Indices) + "]" : "";
            if (rule.Dynamic == null && deep.Length == 0)
                Line($"buf.Add(__base + {rule.Id}{Indices(g)});");
            else
                Line($"buf.AddDynamic(__base + {rule.Id}, {rule.Dynamic ?? "null"}{Indices(g)}{deep});");
            Line(mode == Mode.Sync ? "if (buf.ShouldStop) return;" : "if (failFast) return buf.ToResult();");
        }
        Line("}");
    }
}
