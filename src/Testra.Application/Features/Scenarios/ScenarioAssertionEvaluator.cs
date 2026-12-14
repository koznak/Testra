using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Testra.Application.Features.Scenarios;

public static class ScenarioAssertionEvaluator
{
    private static readonly Regex Placeholder = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);

    public static string ApplyCaptures(string? input, IReadOnlyDictionary<string, string> captures, Action<string>? used = null)
    {
        if (string.IsNullOrEmpty(input) || captures.Count == 0)
        {
            return input ?? string.Empty;
        }

        return Placeholder.Replace(input, match =>
        {
            var key = match.Groups[1].Value.Trim();
            if (!captures.TryGetValue(key, out var value)) return match.Value;
            used?.Invoke(key);
            return value;
        });
    }

    public static bool TryReadJsonPath(string json, string path, out string value)
    {
        value = string.Empty;
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(path) || !path.StartsWith('$'))
        {
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return false;
        }

        using (document)
        {
            var current = document.RootElement;
            var index = 1;
            while (index < path.Length)
            {
                if (path[index] == '.')
                {
                    index++;
                    var start = index;
                    while (index < path.Length && path[index] != '.' && path[index] != '[')
                    {
                        index++;
                    }

                    var name = path[start..index];
                    if (name.Length == 0 || current.ValueKind != JsonValueKind.Object ||
                        !current.TryGetProperty(name, out current))
                    {
                        return false;
                    }

                    continue;
                }

                if (path[index] == '[')
                {
                    var end = path.IndexOf(']', index);
                    if (end < 0)
                    {
                        return false;
                    }

                    var token = path[(index + 1)..end].Trim();
                    if (token.Length >= 2 && token[0] == '"' && token[^1] == '"')
                    {
                        var name = token[1..^1];
                        if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
                        {
                            return false;
                        }
                    }
                    else if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var itemIndex))
                    {
                        if (current.ValueKind != JsonValueKind.Array || itemIndex < 0 || itemIndex >= current.GetArrayLength())
                        {
                            return false;
                        }

                        current = current[itemIndex];
                    }
                    else
                    {
                        return false;
                    }

                    index = end + 1;
                    continue;
                }

                return false;
            }

            value = Render(current);
            return true;
        }
    }

    public static IReadOnlyList<AssertionOutcome> Evaluate(
        IReadOnlyList<ScenarioAssertion> assertions,
        int? statusCode,
        long durationMs,
        string body,
        IReadOnlyList<(string Name, string Value)> headers)
    {
        var outcomes = new List<AssertionOutcome>(assertions.Count);
        foreach (var assertion in assertions)
        {
            outcomes.Add(EvaluateOne(assertion, statusCode, durationMs, body, headers));
        }

        return outcomes;
    }

    public static bool TryCapture(string body, string path, out string value) =>
        TryReadJsonPath(body, path, out value);

    private static AssertionOutcome EvaluateOne(
        ScenarioAssertion assertion,
        int? statusCode,
        long durationMs,
        string body,
        IReadOnlyList<(string Name, string Value)> headers)
    {
        switch (assertion.Kind)
        {
            case ScenarioAssertionKind.Status:
            {
                var label = $"status is {assertion.Expected}";
                if (!int.TryParse(assertion.Expected, NumberStyles.None, CultureInfo.InvariantCulture, out var expected))
                {
                    return new AssertionOutcome($"{label} (expected a status code)", false);
                }

                return statusCode == expected
                    ? new AssertionOutcome(label, true)
                    : new AssertionOutcome("Status", false, assertion.Expected,
                        statusCode?.ToString(CultureInfo.InvariantCulture) ?? "No response");
            }
            case ScenarioAssertionKind.StatusClass:
            {
                var label = $"status is {assertion.Expected}";
                if (assertion.Expected.Length != 3 || !char.IsDigit(assertion.Expected[0]) ||
                    !assertion.Expected.EndsWith("xx", StringComparison.OrdinalIgnoreCase))
                {
                    return new AssertionOutcome($"{label} (expected a class such as 2xx)", false);
                }

                var hundreds = assertion.Expected[0] - '0';
                var passed = statusCode is int code && code / 100 == hundreds;
                return passed
                    ? new AssertionOutcome(label, true)
                    : new AssertionOutcome("Status", false, assertion.Expected,
                        statusCode?.ToString(CultureInfo.InvariantCulture) ?? "No response");
            }
            case ScenarioAssertionKind.BodyContains:
            {
                var label = $"body contains \"{assertion.Expected}\"";
                if (assertion.Expected.Length == 0)
                {
                    return new AssertionOutcome("body contains text (expected text is empty)", false);
                }

                return body.Contains(assertion.Expected, StringComparison.Ordinal)
                    ? new AssertionOutcome(label, true)
                    : new AssertionOutcome("Response body", false, $"Contains {assertion.Expected}", "Text was absent");
            }
            case ScenarioAssertionKind.HeaderEquals:
            {
                var name = assertion.Name ?? string.Empty;
                var label = $"header {name} is \"{assertion.Expected}\"";
                var values = headers.Where(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    .Select(header => header.Value).ToArray();
                return values.Contains(assertion.Expected, StringComparer.Ordinal)
                    ? new AssertionOutcome(label, true)
                    : new AssertionOutcome($"Header {name}", false, assertion.Expected,
                        values.Length == 0 ? "Header was absent" : string.Join(", ", values));
            }
            case ScenarioAssertionKind.JsonEquals:
            {
                var path = assertion.Path ?? string.Empty;
                var label = $"{path} is \"{assertion.Expected}\"";
                if (!TryReadJsonPath(body, path, out var actual))
                {
                    return new AssertionOutcome(path, false, assertion.Expected, "Path was absent");
                }

                return string.Equals(actual, assertion.Expected, StringComparison.Ordinal)
                    ? new AssertionOutcome(label, true)
                    : new AssertionOutcome(path, false, assertion.Expected, actual);
            }
            case ScenarioAssertionKind.DurationUnder:
            {
                var label = $"faster than {assertion.Expected} ms";
                if (!long.TryParse(assertion.Expected, NumberStyles.None, CultureInfo.InvariantCulture, out var limit))
                {
                    return new AssertionOutcome($"{label} (expected a number of milliseconds)", false);
                }

                return durationMs < limit
                    ? new AssertionOutcome(label, true)
                    : new AssertionOutcome("Duration", false, $"Under {assertion.Expected} ms", $"{durationMs} ms");
            }
            default:
                return new AssertionOutcome($"unknown assertion \"{assertion.Kind}\"", false);
        }
    }

    private static string Render(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        _ => element.GetRawText()
    };
}
