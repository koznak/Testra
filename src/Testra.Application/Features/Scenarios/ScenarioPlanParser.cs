using System.Text.Json;
using Testra.Application.Common;
using Testra.Domain.Enums;

namespace Testra.Application.Features.Scenarios;

public static class ScenarioPlanParser
{
    public const int MaxSteps = 8;

    public static Result<ParsedScenario> Parse(string modelOutput)
    {
        if (string.IsNullOrWhiteSpace(modelOutput))
        {
            return Result.Failure<ParsedScenario>("The model returned an empty response.");
        }

        var json = ExtractJsonObject(modelOutput);
        if (json is null)
        {
            return Result.Failure<ParsedScenario>("The model response did not contain a JSON plan.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Result.Failure<ParsedScenario>("The model response was not valid JSON.");
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("steps", out var stepsElement) ||
                stepsElement.ValueKind != JsonValueKind.Array)
            {
                return Result.Failure<ParsedScenario>("The plan needs a steps array.");
            }

            if (stepsElement.GetArrayLength() == 0)
            {
                return Result.Failure<ParsedScenario>("The model returned no steps.");
            }

            var truncated = stepsElement.GetArrayLength() > MaxSteps;
            var steps = new List<ScenarioStep>();
            var index = 0;
            foreach (var element in stepsElement.EnumerateArray())
            {
                if (steps.Count >= MaxSteps)
                {
                    break;
                }

                index++;
                var parsed = ParseStep(element, index);
                if (!parsed.Succeeded || parsed.Value is null)
                {
                    return Result.Failure<ParsedScenario>(parsed.Error ?? $"Step {index} could not be read.");
                }

                steps.Add(parsed.Value);
            }

            return Result.Success(new ParsedScenario(new ScenarioPlan(steps), truncated));
        }
    }

    public static Result<ScenarioStep> FromEditor(
        string? name,
        string? method,
        string? url,
        string? queryText,
        string? headerText,
        string? body,
        string? assertionText,
        string? captureText)
    {
        if (!TryParseMethod(method, out var httpMethod))
        {
            return Result.Failure<ScenarioStep>($"\"{method}\" is not an HTTP method Testra can send.");
        }

        var query = ParsePairs(queryText, "query");
        if (!query.Succeeded || query.Value is null)
        {
            return Result.Failure<ScenarioStep>(query.Error ?? "A query line could not be read.");
        }

        var headers = ParsePairs(headerText, "header");
        if (!headers.Succeeded || headers.Value is null)
        {
            return Result.Failure<ScenarioStep>(headers.Error ?? "A header line could not be read.");
        }

        var assertions = ParseAssertions(assertionText);
        if (!assertions.Succeeded || assertions.Value is null)
        {
            return Result.Failure<ScenarioStep>(assertions.Error ?? "An assertion could not be read.");
        }

        var captures = ParseCaptures(captureText);
        if (!captures.Succeeded || captures.Value is null)
        {
            return Result.Failure<ScenarioStep>(captures.Error ?? "A capture could not be read.");
        }

        return Result.Success(new ScenarioStep(
            string.IsNullOrWhiteSpace(name) ? "Request" : name.Trim(),
            httpMethod,
            (url ?? string.Empty).Trim(),
            query.Value,
            headers.Value,
            body ?? string.Empty,
            assertions.Value,
            captures.Value));
    }

    public static string FormatAssertions(IReadOnlyList<ScenarioAssertion> assertions) =>
        string.Join(Environment.NewLine, assertions.Select(FormatAssertion));

    public static string FormatCaptures(IReadOnlyList<ScenarioCapture> captures) =>
        string.Join(Environment.NewLine, captures.Select(c => $"{c.Path} -> {c.Name}"));

    public static string FormatPairs(IReadOnlyList<ScenarioPair> pairs) =>
        string.Join(Environment.NewLine, pairs.Select(p => $"{p.Key}: {p.Value}"));

    public static bool TryParseMethod(string? text, out HttpMethodType method)
    {
        method = HttpMethodType.Get;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (!Enum.TryParse(text.Trim(), ignoreCase: true, out method))
        {
            return false;
        }

        return Enum.IsDefined(method);
    }

    private static Result<ScenarioStep> ParseStep(JsonElement element, int index)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return Result.Failure<ScenarioStep>($"Step {index} is not an object.");
        }

        var methodText = ReadString(element, "method") ?? "GET";
        if (!TryParseMethod(methodText, out var method))
        {
            return Result.Failure<ScenarioStep>($"Step {index} uses an unknown method \"{methodText}\".");
        }

        var url = ReadString(element, "url") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return Result.Failure<ScenarioStep>($"Step {index} is missing a URL.");
        }

        var name = ReadString(element, "name");
        var query = ReadPairs(element, "query", index);
        if (!query.Succeeded || query.Value is null)
        {
            return Result.Failure<ScenarioStep>(query.Error ?? $"Step {index} has a query Testra cannot read.");
        }

        var headers = ReadPairs(element, "headers", index);
        if (!headers.Succeeded || headers.Value is null)
        {
            return Result.Failure<ScenarioStep>(headers.Error ?? $"Step {index} has a header Testra cannot read.");
        }

        var assertions = ReadAssertions(element, index);
        if (!assertions.Succeeded || assertions.Value is null)
        {
            return Result.Failure<ScenarioStep>(assertions.Error ?? $"Step {index} has an assertion Testra cannot read.");
        }

        var captures = ReadCaptures(element, index);
        if (!captures.Succeeded || captures.Value is null)
        {
            return Result.Failure<ScenarioStep>(captures.Error ?? $"Step {index} has a capture Testra cannot read.");
        }

        var requiresApproval = element.TryGetProperty("requiresApproval", out var approval);
        if (requiresApproval && approval.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return Result.Failure<ScenarioStep>($"Step {index} has an invalid approval flag.");

        return Result.Success(new ScenarioStep(
            string.IsNullOrWhiteSpace(name) ? $"Step {index}" : name.Trim(),
            method,
            url.Trim(),
            query.Value,
            headers.Value,
            ReadString(element, "body") ?? string.Empty,
            assertions.Value,
            captures.Value, ReadString(element, "oauthProfile"),
            element.TryGetProperty("responseContracts", out var contracts) && contracts.ValueKind == JsonValueKind.Array
                ? JsonSerializer.Deserialize<List<Testra.Domain.ValueObjects.ResponseContract>>(contracts,
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)) : null)
        {
            RequiresApproval = requiresApproval && approval.GetBoolean()
        });
    }

    private static Result<IReadOnlyList<ScenarioPair>> ParsePairs(string? text, string label)
    {
        var pairs = new List<ScenarioPair>();
        foreach (var raw in Lines(text))
        {
            var colon = raw.IndexOf(':');
            if (colon <= 0)
            {
                return Result.Failure<IReadOnlyList<ScenarioPair>>($"A {label} line needs a name and a value separated by a colon: \"{raw}\".");
            }

            pairs.Add(new ScenarioPair(raw[..colon].Trim(), raw[(colon + 1)..].Trim()));
        }

        return Result.Success<IReadOnlyList<ScenarioPair>>(pairs);
    }

    public static Result<IReadOnlyList<ScenarioAssertion>> ParseAssertions(string? text)
    {
        var assertions = new List<ScenarioAssertion>();
        foreach (var raw in Lines(text))
        {
            var parsed = ParseAssertionLine(raw);
            if (!parsed.Succeeded || parsed.Value is null)
            {
                return Result.Failure<IReadOnlyList<ScenarioAssertion>>(parsed.Error ?? $"An assertion could not be read: \"{raw}\".");
            }

            assertions.Add(parsed.Value);
        }

        return Result.Success<IReadOnlyList<ScenarioAssertion>>(assertions);
    }

    public static Result<IReadOnlyList<ScenarioCapture>> ParseCaptures(string? text)
    {
        var captures = new List<ScenarioCapture>();
        foreach (var raw in Lines(text))
        {
            var arrow = raw.IndexOf("->", StringComparison.Ordinal);
            if (arrow <= 0 || arrow >= raw.Length - 2)
            {
                return Result.Failure<IReadOnlyList<ScenarioCapture>>($"A capture needs a JSON path and a name: \"{raw}\".");
            }

            var path = raw[..arrow].Trim();
            var name = raw[(arrow + 2)..].Trim();
            if (path.Length == 0 || name.Length == 0)
            {
                return Result.Failure<IReadOnlyList<ScenarioCapture>>($"A capture needs a JSON path and a name: \"{raw}\".");
            }

            captures.Add(new ScenarioCapture(path, name));
        }

        return Result.Success<IReadOnlyList<ScenarioCapture>>(captures);
    }

    private static Result<ScenarioAssertion> ParseAssertionLine(string raw)
    {
        var space = raw.IndexOf(' ');
        var kind = (space < 0 ? raw : raw[..space]).Trim();
        var rest = space < 0 ? string.Empty : raw[(space + 1)..].Trim();
        kind = kind.ToLowerInvariant();

        return kind switch
        {
            "status" => ValueAssertion(ScenarioAssertionKind.Status, rest, raw),
            "statusclass" => ValueAssertion(ScenarioAssertionKind.StatusClass, rest, raw),
            "bodycontains" => ValueAssertion(ScenarioAssertionKind.BodyContains, rest, raw),
            "durationunder" => ValueAssertion(ScenarioAssertionKind.DurationUnder, rest, raw),
            "headerequals" or "header" => SplitAssertion(ScenarioAssertionKind.HeaderEquals, rest, raw, named: true),
            "jsonequals" or "json" => SplitAssertion(ScenarioAssertionKind.JsonEquals, rest, raw, named: false),
            _ => Result.Failure<ScenarioAssertion>($"Testra cannot read this assertion: \"{raw}\".")
        };
    }

    private static Result<ScenarioAssertion> ValueAssertion(string kind, string expected, string raw)
    {
        if (expected.Length == 0)
        {
            return Result.Failure<ScenarioAssertion>($"Testra cannot read this assertion: \"{raw}\".");
        }

        return Result.Success(new ScenarioAssertion(kind, expected, null, null));
    }

    private static Result<ScenarioAssertion> SplitAssertion(string kind, string rest, string raw, bool named)
    {
        var separator = rest.IndexOf(':');
        if (separator <= 0)
        {
            return Result.Failure<ScenarioAssertion>($"Testra cannot read this assertion: \"{raw}\".");
        }

        var left = rest[..separator].Trim();
        var right = rest[(separator + 1)..].Trim();
        if (left.Length == 0)
        {
            return Result.Failure<ScenarioAssertion>($"Testra cannot read this assertion: \"{raw}\".");
        }

        return Result.Success(named
            ? new ScenarioAssertion(kind, right, left, null)
            : new ScenarioAssertion(kind, right, null, left));
    }

    private static string FormatAssertion(ScenarioAssertion assertion) => assertion.Kind switch
    {
        ScenarioAssertionKind.HeaderEquals => $"headerEquals {assertion.Name}: {assertion.Expected}",
        ScenarioAssertionKind.JsonEquals => $"jsonEquals {assertion.Path}: {assertion.Expected}",
        ScenarioAssertionKind.StatusClass => $"statusClass {assertion.Expected}",
        ScenarioAssertionKind.BodyContains => $"bodyContains {assertion.Expected}",
        ScenarioAssertionKind.DurationUnder => $"durationUnder {assertion.Expected}",
        _ => $"{assertion.Kind} {assertion.Expected}"
    };

    private static Result<IReadOnlyList<ScenarioPair>> ReadPairs(JsonElement step, string property, int index)
    {
        if (!step.TryGetProperty(property, out var array) || array.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Result.Success<IReadOnlyList<ScenarioPair>>([]);
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            return Result.Failure<IReadOnlyList<ScenarioPair>>($"Step {index} {property} must be a list.");
        }

        var pairs = new List<ScenarioPair>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return Result.Failure<IReadOnlyList<ScenarioPair>>($"Step {index} has a {property} entry Testra cannot read.");
            }

            var key = ReadString(item, "key") ?? ReadString(item, "name") ?? string.Empty;
            if (key.Length == 0)
            {
                return Result.Failure<IReadOnlyList<ScenarioPair>>($"Step {index} has a {property} entry without a name.");
            }

            pairs.Add(new ScenarioPair(key, ReadString(item, "value") ?? string.Empty));
        }

        return Result.Success<IReadOnlyList<ScenarioPair>>(pairs);
    }

    private static Result<IReadOnlyList<ScenarioAssertion>> ReadAssertions(JsonElement step, int index)
    {
        if (!step.TryGetProperty("assertions", out var array) || array.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Result.Success<IReadOnlyList<ScenarioAssertion>>([]);
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            return Result.Failure<IReadOnlyList<ScenarioAssertion>>($"Step {index} assertions must be a list.");
        }

        var assertions = new List<ScenarioAssertion>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return Result.Failure<IReadOnlyList<ScenarioAssertion>>($"Step {index} has an assertion Testra cannot read.");
            }

            var kind = (ReadString(item, "kind") ?? ReadString(item, "type") ?? string.Empty).Trim();
            if (!IsKnownKind(kind))
            {
                return Result.Failure<IReadOnlyList<ScenarioAssertion>>($"Step {index} uses an unknown assertion \"{kind}\".");
            }

            assertions.Add(new ScenarioAssertion(
                CanonicalKind(kind)!,
                ReadString(item, "expected") ?? string.Empty,
                ReadString(item, "name"),
                ReadString(item, "path")));
        }

        return Result.Success<IReadOnlyList<ScenarioAssertion>>(assertions);
    }

    private static Result<IReadOnlyList<ScenarioCapture>> ReadCaptures(JsonElement step, int index)
    {
        if (!step.TryGetProperty("captures", out var array) || array.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Result.Success<IReadOnlyList<ScenarioCapture>>([]);
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            return Result.Failure<IReadOnlyList<ScenarioCapture>>($"Step {index} captures must be a list.");
        }

        var captures = new List<ScenarioCapture>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return Result.Failure<IReadOnlyList<ScenarioCapture>>($"Step {index} has a capture Testra cannot read.");
            }

            var path = ReadString(item, "path") ?? string.Empty;
            var name = ReadString(item, "name") ?? string.Empty;
            if (path.Length == 0 || name.Length == 0)
            {
                return Result.Failure<IReadOnlyList<ScenarioCapture>>($"Step {index} has a capture without a path and a name.");
            }

            captures.Add(new ScenarioCapture(path, name));
        }

        return Result.Success<IReadOnlyList<ScenarioCapture>>(captures);
    }

    private static bool IsKnownKind(string kind) => CanonicalKind(kind) is not null;

    private static string? CanonicalKind(string kind) => kind.ToLowerInvariant() switch
    {
        "status" => ScenarioAssertionKind.Status,
        "statusclass" => ScenarioAssertionKind.StatusClass,
        "bodycontains" => ScenarioAssertionKind.BodyContains,
        "headerequals" => ScenarioAssertionKind.HeaderEquals,
        "jsonequals" => ScenarioAssertionKind.JsonEquals,
        "durationunder" => ScenarioAssertionKind.DurationUnder,
        _ => null
    };

    private static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => string.Empty,
            _ => value.GetRawText()
        };
    }

    private static IEnumerable<string> Lines(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield break;
        }

        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0)
            {
                yield return trimmed;
            }
        }
    }

    internal static string? ExtractJsonObject(string text)
    {
        var start = text.IndexOf('{');
        if (start < 0)
        {
            return null;
        }

        var depth = 0;
        var inString = false;
        var escape = false;
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (escape)
                {
                    escape = false;
                    continue;
                }

                if (c == '\\')
                {
                    escape = true;
                    continue;
                }

                if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return text.Substring(start, i - start + 1);
                }
            }
        }

        return null;
    }
}
