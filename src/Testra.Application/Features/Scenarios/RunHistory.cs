using System.Security.Cryptography;
using System.Text;
using Testra.Application.Features.Responses;

namespace Testra.Application.Features.Scenarios;

public sealed record Checkpoint(int? Status, long DurationMs, bool Passed, bool TransportFailed,
    bool[] Checks, string[] Sources, string? Origin, string[] Shape, bool Sampled);

public sealed record RunSnapshot(Guid Workspace, Guid? Environment, string PlanKey, Guid Id,
    DateTimeOffset Completed, Checkpoint[] Steps, bool Passed)
{
    public static RunSnapshot Create(Guid workspace, Guid? environment, ScenarioPlan plan, ScenarioRunDto result)
    {
        // Approval is execution metadata, not an expectation or request field.
        var definition = new ScenarioPlan(plan.Steps.Select(s => s with { RequiresApproval = false }).ToArray());
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ScenarioFile.Write(definition))));
        var steps = result.Steps.Select(s =>
        {
            var preview = s.BodyPreview;
            var sampled = s.TransportFailed || preview.EndsWith("… truncated", StringComparison.Ordinal);
            var shape = sampled ? [] : DraftEvidence.Describe(new ResponseSnapshot(s.StatusCode ?? 0, preview, false, []))
                .Split('\n').Skip(1).Where(p => p.StartsWith('$')).Take(24).ToArray();
            return new Checkpoint(s.StatusCode, s.DurationMs, s.Passed, s.TransportFailed,
                s.Assertions.Take(128).Select(a => a.Passed).ToArray(),
                s.Evidence?.Sources.ToArray() ?? [], s.Evidence?.OriginFingerprint, shape, sampled);
        }).ToArray();
        return new(workspace, environment, key, Guid.NewGuid(), DateTimeOffset.UtcNow, steps,
            steps.Length > 0 && steps.Length == plan.Steps.Count && steps.All(s => s.Passed && !s.TransportFailed && s.Origin != null));
    }

    public bool SamePlan(RunSnapshot other) => Workspace == other.Workspace &&
        Environment == other.Environment && PlanKey == other.PlanKey;

    public string Compare(RunSnapshot? prior, int index, bool pinned)
    {
        if (prior == null || !prior.Passed || !SamePlan(prior) || prior.Id == Id ||
            prior.Completed > Completed || index < 0 || index >= Steps.Length || index >= prior.Steps.Length)
            return "No earlier passing baseline for this workspace, environment and scenario.";
        var lines = new List<string>
        {
            $"{(pinned ? "Pinned" : "Previous passing")} run {prior.Id.ToString("N")[..10]} · {prior.Completed:u}",
            $"Current run {Id.ToString("N")[..10]} · {Completed:u}"
        };
        for (var i = 0; i <= index; i++)
        {
            var before = prior.Steps[i];
            var now = Steps[i];
            if (now.Origin == null || before.Origin != now.Origin)
            {
                lines.Add($"Step {i + 1} · destination changed or unavailable. Comparison stops here.");
                break;
            }
            var change = before.Status != now.Status || !now.Passed || !before.Sources.SequenceEqual(now.Sources);
            if (i != index && !change) continue;
            string Code(Checkpoint s) => s.TransportFailed ? "incomplete" : s.Status?.ToString() ?? "unknown";
            lines.Add($"Step {i + 1} · HTTP {Code(before)} → {Code(now)} · {before.DurationMs} → {now.DurationMs} ms");
            if (!now.Passed && (now.TransportFailed || now.Checks.Length != before.Checks.Length))
                lines.Add($"Step {i + 1} · passed → failed");
            foreach (var old in before.Sources.Except(now.Sources).Take(4)) lines.Add($"Earlier source: {old}");
            foreach (var added in now.Sources.Except(before.Sources).Take(4)) lines.Add($"Current source: {added}");
            if (now.TransportFailed) continue;
            if (before.Checks.Length == now.Checks.Length)
                for (var k = 0; k < now.Checks.Length; k++)
                    if (before.Checks[k] && !now.Checks[k]) lines.Add($"Step {i + 1} · check {k + 1} passed → failed");
            if (before.Sampled || now.Sampled) lines.Add("Body comparison unavailable for incomplete previews.");
            else
            {
                foreach (var path in before.Shape.Except(now.Shape).Take(5)) lines.Add($"Only in earlier sample: {path}");
                foreach (var path in now.Shape.Except(before.Shape).Take(5)) lines.Add($"Only in current sample: {path}");
            }
        }
        var summary = string.Join("\n", lines);
        return summary.Length > 8192 ? summary[..8160] + "\nFurther changes omitted." : summary;
    }
}
