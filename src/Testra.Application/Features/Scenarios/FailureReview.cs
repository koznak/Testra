using System.Text.RegularExpressions;
using Testra.Application.Abstractions.Llm;

namespace Testra.Application.Features.Scenarios;

public static class FailureReview
{
    public static string Describe(IReadOnlyList<ScenarioStep> steps, int index, string status,
        IEnumerable<AssertionOutcome> outcomes, bool includeValues)
    {
        var step = steps[index];
        var lines = new List<string> { $"Step {index + 1} · {step.Method} · {status}" };
        foreach (var check in outcomes.Where(a => !a.Passed).Take(8))
        {
            string Short(string? value) => AiPrivacy.Mask((value ?? "missing")[..Math.Min(value?.Length ?? 7, 128)]);
            lines.Add(includeValues ? $"{Short(check.Text)} | expected {Short(check.Expected)} | actual {Short(check.Actual)}"
                : $"Check failed · {check.Text.Split(' ', 2)[0] switch
                {
                    "Status" or "status" => "status", "Duration" => "duration", "JSON" => "JSON",
                    "Header" => "header", _ => "assertion or contract"
                }} · values withheld");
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
