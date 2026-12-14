using System.Text.RegularExpressions;
using Testra.Application.Abstractions.Llm;

namespace Testra.Application.Features.Scenarios;

public static class FailureReview
{
    public static string Describe(IReadOnlyList<ScenarioStep> steps, int index, string status,
        IEnumerable<AssertionOutcome> outcomes, bool includeValues, StepEvidence? evidence = null,
        bool transportFailed = false)
    {
        var step = steps[index];
        var lines = new List<string> { $"Step {index + 1} · {step.Method.ToString().ToUpperInvariant()} · {status}" };
        if (transportFailed)
            lines.Add("Request did not complete. Inspect the local error and destination approval before changing checks.");
        var failures = outcomes.Select((check, i) => (check, i)).Where(x => !x.check.Passed).ToArray();
        foreach (var (check, i) in failures.Take(8))
        {
            string Short(string? value) => AiPrivacy.Mask((value ?? "missing")[..Math.Min(value?.Length ?? 7, 128)]);
            var assertion = step.Assertions.ElementAtOrDefault(i);
            var kind = assertion?.Kind ?? (check.Text.StartsWith("OpenAPI", StringComparison.Ordinal) ? "contract" : "capture");
            var hint = kind switch
            {
                "contract" => "Inspect the reported schema location and content type.",
                "capture" => "Verify the source path exists before using this variable downstream.",
                "jsonEquals" when check.Actual == "Path was absent" => "Path absent. Check response shape and content type.",
                "jsonEquals" => "Check the selected record and variable source before changing the expected value.",
                "durationUnder" => "Compare timing across runs before changing the budget.",
                "headerEquals" => "Check the response header and content negotiation.",
                "status" or "statusClass" => "Check method, destination and payload against the API contract.",
                _ => "Inspect the response against the original check."
            };
            lines.Add($"Step {index + 1} · check {i + 1} · {kind} failed. {hint}");
            if (includeValues)
                lines.Add($"{Short(check.Text)} | expected {Short(check.Expected)} | actual {Short(check.Actual)}");
        }
        if (failures.Length > 8) lines.Add($"{failures.Length - 8} more failed checks omitted.");
        if (evidence != null)
        {
            lines.AddRange(evidence.Sources);
            if (evidence.Limited) lines.Add("Variable source list limited.");
            return string.Join("\n", lines);
        }
        var sources = steps.Take(index).SelectMany((s, i) => s.Captures.Select(c => (c.Name, Step: i + 1))).ToArray();
        var templates = new[] { step.Url, step.Body }.Concat(step.Query.Concat(step.Headers).Select(p => p.Value))
            .Concat(step.Assertions.Select(a => a.Expected));
        var names = templates.SelectMany(t => Regex.Matches(t, @"\{\{([a-zA-Z_][a-zA-Z0-9_]{0,63})\}\}"))
            .Select(m => m.Groups[1].Value).Distinct().Take(16);
        foreach (var name in names)
        {
            var prior = sources.LastOrDefault(c => c.Name == name).Step;
            var label = DraftEvidence.SafeName(name) ? name : "[variable]";
            lines.Add($"{label} · " + (prior == 0 ? "environment or unresolved" : $"capture declared in step {prior}"));
        }
        return string.Join("\n", lines);
    }

    public static ScenarioPlan Retry(ScenarioPlan original, int index, string body)
    {
        if (index < 0 || index >= original.Steps.Count) throw new ArgumentOutOfRangeException(nameof(index));
        // Replay dependencies in order. No assertions, contracts or destinations are editable here.
        return new(original.Steps.Take(index + 1).Select((s, i) => s with
        {
            Body = i == index ? body : s.Body,
            RequiresApproval = true
        }).ToArray());
    }
}
