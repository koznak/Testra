using System.Text.Json;

namespace Testra.Application.Features.Scenarios;

public static class StudioSuite
{
    public static IReadOnlyDictionary<string, string> Build(IEnumerable<TestCaseDraft> selected)
    {
        var files = new Dictionary<string, string>();
        var scenarios = new List<object>();
        var seen = new HashSet<string>();
        foreach (var item in selected)
        {
            var plan = item.Plan;
            if (plan.Steps.Count is 0 or > ScenarioPlanParser.MaxSteps)
                throw new InvalidDataException("Keep each dependent group within eight requests.");
            var key = JsonSerializer.Serialize(plan.Steps.Select(s => s with { Name = "" }));
            if (!seen.Add(key)) continue;
            var json = ScenarioFile.Write(plan);
            var parsed = ScenarioFile.Read(json);
            if (!parsed.Succeeded) throw new InvalidDataException(parsed.Error);
            var path = $"case-{files.Count + 1:D2}.testra.json";
            files.Add(path, json);
            scenarios.Add(new { path, tags = new[] { item.Group.ToLowerInvariant().Replace(' ', '-') } });
        }
        if (files.Count == 0) throw new InvalidDataException("Choose a case to export.");
        files.Add("suite.json", JsonSerializer.Serialize(new { version = 1, scenarios },
            new JsonSerializerOptions { WriteIndented = true }));
        return files;
    }
}
