using System.Collections.Generic;
using System.Linq;

namespace ZenValidation.SourceGenerator;

internal sealed partial class ValidatorEmitter
{
    private enum Mode
    {
        Boolean, Sync, Preflight, Async, Full, Buffered, Bits, FilteredBits, Tokens, First
    }

    private static bool Include(StepModel step, Mode mode)
    {
        if (mode is not (Mode.Preflight or Mode.Async))
            return true;
        if (step.Loop != null)
            return step.Loop.Groups.Any(g => g.Steps.Any(s => Include(s, mode)));
        return (step.Rule?.Async ?? step.Child!.Async) == (mode == Mode.Async);
    }

    private void ReadValue(GroupModel group, StepModel first)
    {
        if (first.Guard == null)
            Line($"var {group.Value} = {group.ValueExpression};");
        else
        {
            Line($"bool read{group.Value} = {first.Guard};");
            Line($"var {group.Value} = read{group.Value} ? {group.ValueExpression} : default!;");
        }
    }

    private void BeginStep(GroupModel group, StepModel step, StepModel first)
    {
        var value = group.Value;
        if (step.Guard != null)
            Line($"if ({(ReferenceEquals(step, first) ? "read" + value : step.Guard)}) {{");
        if (first.Guard != null && !ReferenceEquals(step, first))
            Line($"if (!read{value}) {{ {value} = {group.ValueExpression}; read{value} = true; }}");
    }

    private void WriteGroups(IEnumerable<GroupModel> groups, Mode mode)
    {
        foreach (var g in groups)
        {
            var steps = g.Steps.Where(s => Include(s, mode)).ToArray();
            if (steps.Length == 0)
                continue;
            var conditions = new List<string>();
            if (g.Indices.Count == 0 && mode is Mode.Sync or Mode.Async or Mode.Preflight or Mode.FilteredBits)
                conditions.Add(Mask(g.Root, "mask"));
            var selected = $"(ruleSet == {(g.RuleSet == null ? "null" : DslParser.Quote(g.RuleSet))} || ruleSet == \"*\")";
            var nestedSets = steps.Any(s => s.Loop != null);
            if (_hasRuleSets && !nestedSets)
                conditions.Add(selected);
            var track = g.Stop && g.Steps.Any(s => Include(s, Mode.Preflight)) && g.Steps.Any(s => Include(s, Mode.Async));
            var key = $"{g.Value.Substring(1)}, [{string.Join(", ", g.Indices)}]";
            if (track && mode == Mode.Async)
                conditions.Add($"!buf.Stopped({key})");
            conditions.AddRange(g.Conditions);
            if (conditions.Count != 0)
                Line($"if ({string.Join(" && ", conditions)})");
            Line("{");
            ReadValue(g, steps[0]);
            var cascade = mode is not (Mode.Boolean or Mode.First) && g.Stop && steps.Length > 1;
            var count = mode switch
            {
                Mode.Bits when g.Indices.Count != 0 => "(failures, higher)",
                Mode.Bits or Mode.FilteredBits => "failures",
                Mode.Tokens or Mode.Full => "written",
                _ => "buf.Count"
            };
            if (cascade || track && mode == Mode.Preflight)
                Line($"var before{g.Value} = {count};");
            bool nonNull = false;
            for (int i = 0; i < steps.Length; i++)
            {
                var step = steps[i];
                if (cascade && i > 0)
                    Line($"if ({count} == before{g.Value}) {{");
                if (_hasRuleSets && nestedSets && step.Loop == null)
                    Line($"if ({selected}) {{");
                BeginStep(g, step, steps[0]);
                if (step.Loop != null)
                    WriteLoop(g, step.Loop, mode);
                else if (step.Child != null)
                    WriteChild(g, step.Child, mode);
                else
                {
                    var rule = step.Rule!;
                    WriteRule(g, rule, mode, nonNull);
                    if (step.Guard == null && (g.Stop || mode is Mode.Boolean or Mode.First))
                        nonNull |= rule.RequiresValue;
                }
                if (step.Guard != null)
                    Line("}");
                if (_hasRuleSets && nestedSets && step.Loop == null)
                    Line("}");
                if (cascade && i > 0)
                    Line("}");
            }
            if (track && mode == Mode.Preflight)
                Line($"if (before{g.Value} != buf.Count) buf.Stop({key});");
            Line("}");
        }
    }

    private static string Indices(GroupModel g) => string.Concat(g.Indices.Take(2).Select(index => ", " + index));

    private void WriteLoop(GroupModel g, LoopModel loop, Mode mode)
    {
        var v = g.Value;
        var i = loop.Index;
        var item = "item" + i;
        if (mode == Mode.Boolean && loop.Kind == "Length" && loop.Guard && d.Key == null &&
            d.ReferenceModel && loop.Groups.All(g => g.Steps.All(s => s.Rule != null)))
        {
            var span = "remaining" + i;
            var check = "__CheckItem" + i;
            Line($"global::System.ReadOnlySpan<{loop.Element}?> {span} = {v};");
            Line($"while ({span}.Length >= 4) {{");
            Line($"if (!{check}({span}[0]) || !{check}({span}[1]) || !{check}({span}[2]) || !{check}({span}[3])) return false;");
            Line($"{span} = {span}.Slice(4); }}");
            Line($"foreach (var entry in {span}) if (!{check}(entry)) return false;");
            Line(Inline);
            Line($"bool {check}({loop.Element}? {item}) {{");
            Line($"if ({item} is null) return true;");
            WriteGroups(loop.Groups, mode);
            Line("return true; }");
            return;
        }
        if (loop.Kind == "Immutable")
            Line($"if (!{v}.IsDefaultOrEmpty) {{");
        else
            Line($"if ({v} is not null) {{");
        if (mode == Mode.Bits)
            Line($"if ({v}.Length > {(128 - _prefix) / _stride}) return __Wide({Arguments}, {v}, failures{RuleSetArgument});");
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
        if (loop.Guard)
            Line($"if ({item} is null) continue;");
        WriteGroups(loop.Groups, mode);
        Line("} }");
    }

    private void WriteChild(GroupModel g, Child child, Mode mode)
    {
        var v = g.Value;
        Line(child.Nullable ? $"if ({v} is not null) {{" : "{");
        var receiver = child.Receiver;
        var rs = d.Key != null || g.RuleSet != null ? "null" : "ruleSet";
        if (mode == Mode.Boolean)
            Line($"if (!{receiver}.IsValid(in {v}, {rs})) return false;");
        else if (mode == Mode.Sync)
        {
            Line("int offset = buf.Count;");
            Line($"{receiver}.AppendErrors(in {v}, ref buf, PropertyMask.All, {rs});");
            Line($"buf.Prefix(offset, __path{child.Id}, [{string.Join(", ", g.Indices)}]); if (buf.ShouldStop) return;");
        }
        else
        {
            if (child.Async)
                Line($"var result = await (failFast ? {receiver}.ValidateFirstAsync({v}, cancellationToken, {rs}) : {receiver}.ValidateAsync({v}, cancellationToken, {rs})).ConfigureAwait(false);");
            else
                Line($"var result = failFast ? {receiver}.ValidateFirst(in {v}, {rs}) : {receiver}.Validate(in {v}, {rs});");
            Line($"foreach (var error in result) buf.AddChild(error, __path{child.Id}, [{string.Join(", ", g.Indices)}]);");
            Line("if (failFast && buf.Count != 0) return buf.ToResult();");
        }
        Line("}");
    }

    private void WriteRule(GroupModel g, RuleModel rule, Mode mode, bool nonNull)
    {
        var condition = rule.Test(g.Value, nonNull);
        if (rule.Async)
        {
            Line("cancellationToken.ThrowIfCancellationRequested();");
            Line($"var pending{rule.Id} = {condition};");
            Line($"bool valid{rule.Id} = pending{rule.Id}.IsCompletedSuccessfully ? pending{rule.Id}.Result : await pending{rule.Id}.ConfigureAwait(false);");
            Line("cancellationToken.ThrowIfCancellationRequested();");
            condition = "!valid" + rule.Id;
        }
        Line($"if ({condition}) {{");
        if (mode == Mode.Boolean)
            Line("return false;");
        else if (mode == Mode.Bits && g.Indices.Count != 0)
            Line($"int bit = {rule.Id} + {g.Indices[0]} * {_stride}; if (bit < 64) failures |= 1UL << bit; else higher |= 1UL << (bit - 64);");
        else if (mode is Mode.Bits or Mode.FilteredBits)
            Line($"failures |= 1UL << {rule.Id};");
        else if (mode == Mode.Full)
        {
            Line($"if (written++ == 0) first = new(__base + {rule.Id}{Indices(g)}); else {{");
            if (g.Indices.Count != 0 || d.Rules.Count > 16 || d.Rules.Take(rule.Id).Any(r => r.Arity != 0))
                Line("if (written - 2 == tokens.Length) tokens = ValidationBuffer.Grow(tokens, ref rented);");
            Line($"tokens[written - 2] = new(__base + {rule.Id}{Indices(g)}); }}");
        }
        else if (mode == Mode.First)
            Line($"return ValidationResult.FromToken(new ValidationToken(__base + {rule.Id}{Indices(g)}));");
        else if (mode == Mode.Tokens)
            Line($"if ((uint)written < (uint)destination.Length) destination[written] = new(__base + {rule.Id}{Indices(g)}); written++;");
        else
        {
            var deep = g.Indices.Count > 2 ? ", [" + string.Join(", ", g.Indices) + "]" : "";
            if (rule.Dynamic == null && deep.Length == 0)
                Line($"buf.Add(__base + {rule.Id}{Indices(g)});");
            else
            {
                if (mode == Mode.Sync)
                    Line($"if (buf.TokensOnly) buf.Add(__base + {rule.Id}{Indices(g)}); else");
                Line($"buf.AddDynamic(__base + {rule.Id}, {rule.Dynamic ?? "null"}{Indices(g)}{deep});");
            }
            if (mode != Mode.Buffered)
                Line(mode == Mode.Sync ? "if (buf.ShouldStop) return;" : "if (failFast) return buf.ToResult();");
        }
        Line("}");
    }
}
