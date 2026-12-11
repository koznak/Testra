using System.Text.RegularExpressions;
using Testra.Domain.Entities;

namespace Testra.Domain.Services;

public sealed partial class VariableResolver
{
    private static readonly Regex VariablePattern = VariableRegex();

    public static bool IsReference(string value)
    {
        var match = VariablePattern.Match(value);
        return match.Success && match.Length == value.Length;
    }

    public string Resolve(string input, VariableResolutionContext context)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        return VariablePattern.Replace(input, match =>
        {
            var key = match.Groups[1].Value;
            if (context.TryGetValue(key, out var value))
            {
                return value;
            }

            return match.Value;
        });
    }

    public VariableResolutionContext BuildContext(
        IEnumerable<Variable>? environmentVariables = null,
        IEnumerable<Variable>? collectionVariables = null,
        IEnumerable<Variable>? globalVariables = null)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Merge(IEnumerable<Variable>? vars)
        {
            if (vars is null)
            {
                return;
            }

            foreach (var variable in vars.Where(v => v.IsEnabled && !string.IsNullOrWhiteSpace(v.Key)))
            {
                map[variable.Key] = variable.Value;
            }
        }

        // Lower precedence first so higher can overwrite.
        Merge(globalVariables);
        Merge(collectionVariables);
        Merge(environmentVariables);

        return new VariableResolutionContext(map);
    }

    [GeneratedRegex(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled)]
    private static partial Regex VariableRegex();
}

public sealed class VariableResolutionContext
{
    private readonly IReadOnlyDictionary<string, string> _values;

    public VariableResolutionContext(IReadOnlyDictionary<string, string> values)
    {
        _values = values;
    }

    public bool TryGetValue(string key, out string value) => _values.TryGetValue(key, out value!);

    public IReadOnlyDictionary<string, string> Values => _values;
}
