using System;
using System.Text.RegularExpressions;

namespace ZenValidation;

internal static class MessageTemplate
{
    internal static string Expand(string text, string displayName, string rule, Func<int, string?> argument)
    {
        return Regex.Replace(text, @"\{(PropertyName|MinLength|MaxLength|ComparisonValue)\}", match =>
        {
            if (match.Value == "{PropertyName}")
                return displayName;
            var index = (match.Value, rule) switch
            {
                ("{MinLength}", "MinimumLength" or "MinLength" or "Length" or "ExactLength") => 0,
                ("{MaxLength}", "MaximumLength" or "MaxLength" or "ExactLength") => 0,
                ("{MaxLength}", "Length") => 1,
                ("{ComparisonValue}", "Equal" or "NotEqual" or "GreaterThan" or "GreaterThanOrEqualTo" or "LessThan" or "LessThanOrEqualTo") => 0,
                _ => -1
            };
            return index < 0 ? match.Value : argument(index) ?? match.Value;
        });
    }
}
