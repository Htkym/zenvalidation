using System.Globalization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ZenValidation.AspNetCore;

public sealed class ZenValidationOpenApiSchemaTransformer<TModel, TValidator> : IOpenApiSchemaTransformer
    where TValidator : IValidationSchemaProvider<TModel>
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type != typeof(TModel) || schema.Properties is null)
            return Task.CompletedTask;

        var policy = context.JsonTypeInfo.Options.PropertyNamingPolicy;
        foreach (ref readonly var rule in TValidator.Schema.Constraints)
        {
            var name = rule.JsonPropertyName ?? policy?.ConvertName(rule.PropertyName) ?? rule.PropertyName;
            if (!schema.Properties.TryGetValue(name, out var property))
                continue;
            if (rule.IsRequired)
                (schema.Required ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);

            if (property is not OpenApiSchema target)
                continue;
            if ((target.Type & JsonSchemaType.Array) == JsonSchemaType.Array)
            {
                target.MinItems = rule.MinLength ?? target.MinItems;
                target.MaxItems = rule.MaxLength ?? target.MaxItems;
            }
            else
            {
                target.MinLength = rule.MinLength ?? target.MinLength;
                target.MaxLength = rule.MaxLength ?? target.MaxLength;
            }
            if (rule.Minimum is { } min)
            {
                var value = min.ToString("R", CultureInfo.InvariantCulture);
                if (rule.ExclusiveMinimum)
                    target.ExclusiveMinimum = value;
                else
                    target.Minimum = value;
            }
            if (rule.Maximum is { } max)
            {
                var value = max.ToString("R", CultureInfo.InvariantCulture);
                if (rule.ExclusiveMaximum)
                    target.ExclusiveMaximum = value;
                else
                    target.Maximum = value;
            }
            target.Pattern = rule.Pattern ?? target.Pattern;
            target.Format = rule.Format ?? target.Format;
        }
        return Task.CompletedTask;
    }
}
