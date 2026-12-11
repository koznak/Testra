using System.Globalization;
using System.Text.Json;
using Testra.Application.Features.Scenarios;

namespace Testra.Application.Features.Responses;

public sealed record ResponseSnapshot(int Status, string Body, bool Truncated,
    IReadOnlyList<ResponseHeader> Headers);

public sealed record ResponseHeader(string Name, string Value);

public sealed record ResponseDifference(string Path, string? Baseline, string? Current, ScenarioAssertion? Assertion)
{
    public string Label => $"{(Baseline is null ? "Added" : Current is null ? "Removed" : "Changed")}  {Path}";
}

public sealed record ResponseComparison(IReadOnlyList<ResponseDifference> Differences, string Note);

public static class ResponseComparer
{
    private const int DifferenceLimit = 1000;

    public static ResponseComparison Compare(ResponseSnapshot baseline, ResponseSnapshot current,
        IReadOnlySet<string> ignoredPaths, IEnumerable<string> headerNames)
    {
        var differences = new List<ResponseDifference>();
        if (baseline.Status != current.Status)
        {
            var expected = baseline.Status.ToString(CultureInfo.InvariantCulture);
            differences.Add(new("Status", expected, current.Status.ToString(CultureInfo.InvariantCulture),
                new(ScenarioAssertionKind.Status, expected, null, null)));
        }

        foreach (var name in headerNames.Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var before = HeaderValue(baseline, name);
            var after = HeaderValue(current, name);
            if (before != after)
                differences.Add(new($"Header {name}", before, after, null));
        }

        if (baseline.Truncated || current.Truncated)
            return new(differences, "One response was truncated. Body comparison and body assertions are unavailable.");

        try
        {
            using var before = JsonDocument.Parse(baseline.Body);
            using var after = JsonDocument.Parse(current.Body);
            Walk(before.RootElement, after.RootElement, "$", true, ignoredPaths, differences);
        }
        catch (JsonException)
        {
            if (baseline.Body != current.Body)
                differences.Add(new("Body", baseline.Body, current.Body, null));
            return new(differences, "At least one body is not JSON. Compared body text.");
        }

        return new(differences, differences.Count >= DifferenceLimit ? "Showing the first 1,000 differences." :
            differences.Count == 0 ? "No differences in the selected fields." : $"{differences.Count} differences.");
    }

    private static string? HeaderValue(ResponseSnapshot snapshot, string name)
    {
        var values = snapshot.Headers.Where(header => string.Equals(header.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(header => header.Value).ToArray();
        return values.Length == 0 ? null : string.Join("\n", values);
    }

    private static void Walk(JsonElement before, JsonElement after, string path, bool assertionPath,
        IReadOnlySet<string> ignored, List<ResponseDifference> output)
    {
        if (output.Count >= DifferenceLimit || ignored.Contains(path))
            return;

        if (before.ValueKind == JsonValueKind.Object && after.ValueKind == JsonValueKind.Object)
        {
            var keys = before.EnumerateObject().Select(p => p.Name).Concat(after.EnumerateObject().Select(p => p.Name))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                before.TryGetProperty(key, out var oldValue);
                after.TryGetProperty(key, out var newValue);
                var plain = key.Length > 0 && key.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-');
                var childPath = plain ? $"{path}.{key}" : $"{path}[{JsonSerializer.Serialize(key)}]";
                Walk(oldValue, newValue, childPath, assertionPath && plain, ignored, output);
                if (output.Count >= DifferenceLimit) break;
            }
            return;
        }

        if (before.ValueKind == JsonValueKind.Array && after.ValueKind == JsonValueKind.Array)
        {
            var a = before.GetArrayLength();
            var b = after.GetArrayLength();
            for (var index = 0; index < Math.Max(a, b) && output.Count < DifferenceLimit; index++)
                Walk(index < a ? before[index] : default, index < b ? after[index] : default,
                    $"{path}[{index}]", assertionPath, ignored, output);
            return;
        }

        if (before.ValueKind != JsonValueKind.Undefined && after.ValueKind != JsonValueKind.Undefined &&
            JsonElement.DeepEquals(before, after))
            return;

        var oldText = Render(before);
        var newText = Render(after);
        var assertion = assertionPath && before.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array) &&
            oldText is { Length: > 0 } && oldText == oldText.Trim() &&
            !oldText.Contains('\r') && !oldText.Contains('\n') && !oldText.Contains("{{", StringComparison.Ordinal)
            ? new ScenarioAssertion(ScenarioAssertionKind.JsonEquals, oldText, null, path)
            : null;
        output.Add(new(path, oldText, newText, assertion));
    }

    private static string? Render(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined => null,
        JsonValueKind.String => value.GetString(),
        _ => value.GetRawText()
    };
}
