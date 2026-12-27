using System.Collections.Immutable;
using System.Linq;

namespace ZenValidation.SourceGenerator;

internal static class PlanMarkdownEmitter
{
    public static string Emit(ImmutableArray<ValidatorModel> models) => $"""
        #if false

        | Validator | Model | Mode | Property | Rule | Reads |
        | --- | --- | --- | --- | --- | --- |
        {string.Join("\n", models.Select(m => m.Plan))}
        #endif
        """;
}
