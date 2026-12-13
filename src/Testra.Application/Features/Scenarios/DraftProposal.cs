using System.Text.Json;
using Testra.Application.Common;

namespace Testra.Application.Features.Scenarios;

// Keep the model's allowed output narrower than trusted, versioned scenario files.
internal static class DraftProposal
{
    public static Result<DraftedScenario> Read(string reply)
    {
        const string invalid = "The model returned an incomplete or unsupported plan. Review the description and try again.";
        if (string.IsNullOrWhiteSpace(reply) || reply.Length > 256 * 1024)
            return Result.Failure<DraftedScenario>("The model response was empty or too large.");

        var json = reply.Trim();
        var start = json.IndexOf('\n');
        if (json.StartsWith("```", StringComparison.Ordinal) && json.EndsWith("```", StringComparison.Ordinal)
            && start >= 0 && start < json.Length - 4)
            json = json[(start + 1)..^3].Trim();

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            if (!Fields(root, "steps") || !root.TryGetProperty("steps", out var steps) ||
                steps.ValueKind != JsonValueKind.Array)
                return Result.Failure<DraftedScenario>(invalid);
            if (steps.GetArrayLength() > ScenarioPlanParser.MaxSteps)
                return Result.Failure<DraftedScenario>("The draft exceeds eight steps. Split the goal into smaller scenarios. No steps were imported.");

            foreach (var step in steps.EnumerateArray())
            {
                if (!Fields(step, "name", "method", "url", "query", "headers", "body", "assertions", "captures") ||
                    !step.TryGetProperty("method", out var method) || method.ValueKind != JsonValueKind.String ||
                    !Enum.GetNames<Domain.Enums.HttpMethodType>().Contains(method.GetString(), StringComparer.OrdinalIgnoreCase) ||
                    !step.TryGetProperty("url", out var url) || url.ValueKind != JsonValueKind.String ||
                    !Items(step, "headers", "key", "value") || !Items(step, "query", "key", "value") ||
                    !Items(step, "assertions", "kind", "expected", "name", "path") ||
                    !Items(step, "captures", "path", "name"))
                    return Result.Failure<DraftedScenario>(invalid);
            }

            var parsed = ScenarioPlanParser.Parse(json);
            if (parsed.Value is not { Truncated: false } value || value.Plan.Steps.Any(s =>
                s.Captures.Any(c => !c.Path.StartsWith('$') || string.IsNullOrWhiteSpace(c.Name)) ||
                s.Assertions.Any(a => !Valid(a))))
                return Result.Failure<DraftedScenario>(invalid);
            var guarded = value.Plan.Steps.Select(step => step with { RequiresApproval = true }).ToArray();
            return Result.Success(new DraftedScenario(new ScenarioPlan(guarded), null));
        }
        catch (JsonException)
        {
            return Result.Failure<DraftedScenario>(invalid);
        }
    }

    // Split only whole, independently valid groups. Never silently drop a capture dependency.
    internal static IReadOnlyList<ScenarioPlan>? Split(string text)
    {
        if (text.Length > 256 * 1024) return null;
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            if (!Fields(root, "steps") || !root.TryGetProperty("steps", out var items) ||
                items.ValueKind != JsonValueKind.Array || items.GetArrayLength() is <= ScenarioPlanParser.MaxSteps or > 64)
                return null;
            var plans = new List<ScenarioPlan>();
            var captures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var steps in items.EnumerateArray().Chunk(ScenarioPlanParser.MaxSteps))
            {
                var json = JsonSerializer.Serialize(new { steps });
                if (Read(json).Value is not { } part) return null;
                foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                    json, @"\{\{([^{}]+)\}\}"))
                    if (captures.Contains(match.Groups[1].Value.Trim())) return null;
                plans.Add(part.Plan);
                foreach (var c in part.Plan.Steps.SelectMany(s => s.Captures)) captures.Add(c.Name);
            }
            return plans;
        }
        catch (JsonException) { return null; }
    }

    private static bool Fields(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in obj.EnumerateObject())
        {
            if (!names.Contains(field.Name) || !seen.Add(field.Name)) return false;
            if (field.Name is "steps" or "headers" or "query" or "assertions" or "captures") continue;
            if (field.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) return false;
        }
        return true;
    }

    private static bool Items(JsonElement step, string field, params string[] names)
    {
        if (!step.TryGetProperty(field, out var items)) return true;
        return items.ValueKind == JsonValueKind.Array && items.GetArrayLength() <= 256 &&
            items.EnumerateArray().All(item => Fields(item, names) &&
                item.TryGetProperty(names[0], out var key) && key.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(key.GetString()) &&
                item.TryGetProperty(names[1], out var value) && value.ValueKind != JsonValueKind.Null);
    }

    private static bool Valid(ScenarioAssertion check) => check.Kind switch
    {
        ScenarioAssertionKind.Status => check.Expected.Length == 3 &&
            int.TryParse(check.Expected, out var status) && status is >= 100 and <= 599,
        ScenarioAssertionKind.StatusClass => check.Expected is "2xx" or "3xx" or "4xx" or "5xx",
        ScenarioAssertionKind.DurationUnder => long.TryParse(check.Expected, out var ms) && ms > 0,
        ScenarioAssertionKind.JsonEquals => check.Path?.StartsWith('$') == true,
        ScenarioAssertionKind.HeaderEquals => !string.IsNullOrWhiteSpace(check.Name),
        ScenarioAssertionKind.BodyContains => check.Expected.Length > 0,
        _ => false
    };
}
