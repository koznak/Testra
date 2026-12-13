using System.Text.Json;
using System.Text.RegularExpressions;
using Testra.Application.Features.Scenarios;

namespace Testra.Infrastructure.ImportExport;

internal static class PostmanScripts
{
    // Match complete statements only. Discard the entire conversion of a mixed event.
    private const string Path = @"pm\.response\.json\(\)(?<path>(?:\.\w+|\[\d+\])+)";
    private const string Quoted = """(?:"[^"\\]*"|'[^'\\]*')""";
    private const string Check = @"(?:pm\.response\.to\.have\.status\(\s*(?<status>[1-5]\d\d)\s*\)" +
        @"|pm\.expect\(\s*pm\.response\.responseTime\s*\)\.to\.be\.below\(\s*(?<duration>\d+)\s*\)" +
        @"|pm\.expect\(\s*" + Path + @"\s*\)\.to\.(?:equal|eql)\(\s*(?<expected>" + Quoted + @"|-?\d+(?:\.\d+)?|true|false)\s*\))";
    private static readonly Regex Statement = new(
        @"\G\s*(?:pm\.test\(\s*" + Quoted + @"\s*,\s*(?:function\s*\(\s*\)|\(\s*\)\s*=>)\s*\{\s*" +
        Check + @"\s*;?\s*\}\s*\)|" + Check +
        @"|pm\.(?:environment|collectionVariables|variables)\.set\(\s*(?<name>" + Quoted + @")\s*,\s*" + Path +
        @"\s*\))\s*(?:;|$)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));

    public static PostmanTests Convert(IEnumerable<JsonElement> events)
    {
        var result = new PostmanTests();
        foreach (var entry in events)
        {
            if (entry.TryGetProperty("disabled", out var disabled) && disabled.ValueKind == JsonValueKind.True) continue;
            if (!entry.TryGetProperty("script", out var script) || !script.TryGetProperty("exec", out var exec)) continue;
            var source = (exec.ValueKind == JsonValueKind.Array
                ? string.Join("\n", exec.EnumerateArray().Select(line => line.GetString()))
                : exec.GetString() ?? "").Trim();
            if (source.Length == 0) continue;
            var test = entry.GetProperty("listen").GetString() == "test";
            if (test && TryConvert(source, result)) continue;
            result.UnsupportedEvents.Add(entry.GetRawText());
            result.Warnings.Add(test ? "Unconverted test script" : "Unconverted pre-request script");
        }
        return result;
    }

    private static bool TryConvert(string source, PostmanTests result)
    {
        if (source.Length > 32768) return false;
        var assertions = new List<ScenarioAssertion>();
        var captures = new List<ScenarioCapture>();
        try
        {
            for (var offset = 0; offset < source.Length;)
            {
                var match = Statement.Match(source, offset);
                if (!match.Success) return false;
                offset += match.Length;
                string Field(string name) => match.Groups[name].Value;
                var path = "$" + Field("path");
                if (Field("status") is { Length: > 0 } status)
                    assertions.Add(new(ScenarioAssertionKind.Status, status, null, null));
                else if (Field("duration") is { Length: > 0 } duration)
                    assertions.Add(new(ScenarioAssertionKind.DurationUnder, duration, null, null));
                else if (Field("name") is { Length: > 2 } name)
                    captures.Add(new(path, name[1..^1]));
                else if (Field("expected") is { Length: > 0 } expected)
                    assertions.Add(new(ScenarioAssertionKind.JsonEquals,
                        expected[0] is '"' or '\'' ? expected[1..^1] : expected, null, path));
                else return false;
            }
        }
        catch (RegexMatchTimeoutException) { return false; }
        result.Assertions.AddRange(assertions);
        result.Captures.AddRange(captures);
        return true;
    }
}
