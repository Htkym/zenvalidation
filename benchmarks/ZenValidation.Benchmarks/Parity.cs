using FV = FluentValidation.Results;
using IV = Immediate.Validations.Shared;
using ZA = ZeroAlloc.Validation;

namespace ZenValidation.Benchmarks;

internal static class Parity
{
    public static void Check(
        string[] expected, List<Handwritten.Failure>? manual, bool decision,
        FV.ValidationResult fluent, global::ValiCraft.ValidationErrors? craft, ZA.ValidationResult zero,
        IV.ValidationResult immediate, IEnumerable<string> annotations)
    {
        Paths("Handwritten", expected, decision, manual?.Select(e => e.Path) ?? []);
        Paths("FluentValidation", expected, fluent.IsValid, fluent.Errors.Select(e => e.PropertyName));
        Paths("ValiCraft", expected, craft is null, craft?.Errors.Select(e => e.TargetPath) ?? []);
        Paths("ZeroAlloc.Validation", expected, zero.IsValid, zero.Failures.ToArray().Select(e => e.PropertyName));
        Paths("Immediate.Validations", expected, immediate.IsValid, immediate.Errors.Select(e => e.PropertyName));
        var dataAnnotations = annotations.ToArray();
        Paths("Microsoft.Extensions.Validation", expected, dataAnnotations.Length == 0, dataAnnotations);
    }

    public static void CheckZen(string[] expected, ValidationResult result, ValidationResult first, bool decision,
        int count, ReadOnlySpan<ValidationToken> tokens)
    {
        Paths("ZenValidation", expected, result.IsValid, Enumerable.Range(0, result.Count).Select(i => result[i].PropertyPath));
        if (decision != result.IsValid || count != result.Count ||
            first.Count != Math.Min(1, count) || (count > 0 && first[0].Token != result[0].Token))
            throw new InvalidOperationException("Inconsistent decision, first failure or token count.");

        for (int i = 0; i < Math.Min(count, tokens.Length); i++)
            if (tokens[i] != result[i].Token)
                throw new InvalidOperationException($"Incorrect token at offset {i}.");
    }

    public static void Paths(string name, string[] expected, bool isValid, IEnumerable<string> actual)
    {
        var observed = actual.Order(StringComparer.Ordinal).ToArray();
        if (isValid != (expected.Length == 0) || !expected.Order(StringComparer.Ordinal).SequenceEqual(observed))
            throw new InvalidOperationException(
                $"{name} expected [{string.Join(", ", expected)}], got [{string.Join(", ", observed)}], valid={isValid}.");
    }
}
