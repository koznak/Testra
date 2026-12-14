using System.Text.Json;
using System.Text.Json.Nodes;
using Testra.Application.Features.Responses;

namespace Testra.Application.Features.Scenarios;

public enum EvidenceKind { Documented, Observed, Developer, Inferred }
public sealed record TestEvidence(EvidenceKind Kind, string Location, string Reason);
public sealed record TestCaseDraft(string Group, string Change, TestEvidence Evidence, ScenarioPlan Plan);

public static class TestDesigner
{
    // Each candidate is an independent plan. Duplicate submissions stay together.
    public static IReadOnlyList<TestCaseDraft> Generate(ScenarioStep request, ResponseSnapshot? response,
        ResponseComparison? comparison = null, IReadOnlyList<ScenarioAssertion>? rules = null)
    {
        var cases = new List<TestCaseDraft>();
        var seen = new HashSet<(string Body, ScenarioAssertion Check)>();
        void Add(string group, string label, EvidenceKind kind, string source, string reason,
            ScenarioAssertion check, string? body = null)
        {
            var assertions = request.Assertions.Append(check).Distinct().ToArray();
            var step = request with { Name = label, Assertions = assertions, Body = body ?? request.Body, RequiresApproval = true };
            var plan = new ScenarioPlan([step]);
            if (seen.Add((step.Body, check)))
                cases.Add(new(group, label, new(kind, source, reason), plan));
        }

        foreach (var rule in rules ?? [])
            Add("Developer rules", "Check developer expectation", EvidenceKind.Developer, request.Name,
                "Explicitly supplied expectation.", rule);
        foreach (var contract in request.ResponseContracts?.Take(12) ?? [])
            if (contract.Status is ['2', >= '0' and <= '9', >= '0' and <= '9'])
            {
                Add("Contract", "Validate " + contract.Status, EvidenceKind.Documented,
                    $"responses/{contract.Status}/{contract.MediaType}", "Imported response schema and status.",
                    new("status", contract.Status, null, null));
                foreach (var assertion in RequiredConstants(contract.Schema))
                    Add("Contract", "Validate " + assertion.Path, EvidenceKind.Documented,
                        $"responses/{contract.Status}/{contract.MediaType}/properties/{assertion.Path![2..]}",
                        "Required property with a single documented value.", assertion);
            }
        if (response != null)
        {
            const string observed = "Single observation. Confirm stability before adopting.";
            Add(response.Status is >= 200 and < 300 ? "Happy path" : "Observed status", "Check status",
                EvidenceKind.Observed, "response.status", observed, new("status", response.Status.ToString(), null, null));
            foreach (var h in response.Headers.Where(h => h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Take(1))
                if (SafeValue(h.Value)) Add("Headers", "Check media type", EvidenceKind.Observed, "Content-Type", observed,
                    new("headerEquals", h.Value, "Content-Type", null));
            foreach (var field in Fields(response))
                Add("Response", "Check " + field.Path, EvidenceKind.Observed, field.Path!, observed, field);
        }
        foreach (var diff in comparison?.Differences.Take(20) ?? [])
            if (diff.Assertion is { } assertion && SafeValue(assertion.Expected))
                Add("Baseline", "Compare " + diff.Path, EvidenceKind.Observed, diff.Path,
                    "Previous response differs. Confirm the baseline is authoritative.", assertion);
        const string review = "Suggested only. Set the expected result from your API requirements.";
        Add("Performance", "Response under 1 second", EvidenceKind.Inferred, request.Name, review,
            new("durationUnder", "1000", null, null));
        if (request.Body.Length is 0 or > 32768) return cases;
        try
        {
            if (JsonNode.Parse(request.Body, documentOptions: new() { MaxDepth = 24 }) is not JsonObject obj) return cases;
            foreach (var (key, value) in obj.Where(x => DraftEvidence.SafeName(x.Key)).Take(6))
            {
                void Variant(string group, string description, JsonNode? replacement)
                {
                    var clone = (JsonObject)obj.DeepClone();
                    if (group == "Missing fields") clone.Remove(key);
                    else clone[key] = replacement;
                    Add(group, description + key, EvidenceKind.Inferred, "$." + key, review,
                        new("statusClass", "4xx", null, null), clone.ToJsonString());
                }
                Variant("Missing fields", "Remove ", null);
                Variant("Types", "Change type of ", value is JsonObject ? new JsonArray() : new JsonObject());
                if (value?.GetValueKind() == JsonValueKind.Number) Variant("Boundaries", "Set zero for ", 0);
                if (value?.GetValueKind() == JsonValueKind.String) Variant("Boundaries", "Empty ", "");
            }
            if (request.Method == Testra.Domain.Enums.HttpMethodType.Post)
            {
                var first = request with { Name = "Initial submission", RequiresApproval = true };
                var second = first with { Name = "Repeat submission", Assertions = [new("status", "409", null, null)] };
                cases.Add(new("Duplicates", "Submit twice", new(EvidenceKind.Inferred, request.Name,
                    "Two writes. Confirm conflict semantics and use disposable data."), new([first, second])));
            }
        }
        catch (JsonException) { /* Non-JSON bodies still support response checks. */ }
        return cases;
    }

    private static IReadOnlyList<ScenarioAssertion> RequiredConstants(string schema)
    {
        if (string.IsNullOrEmpty(schema) || schema.Length > 65536) return [];
        var checks = new List<ScenarioAssertion>();
        try
        {
            using var doc = JsonDocument.Parse(schema, new JsonDocumentOptions { MaxDepth = 32 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("properties", out var properties) ||
                properties.ValueKind != JsonValueKind.Object || !root.TryGetProperty("required", out var required) ||
                required.ValueKind != JsonValueKind.Array) return [];
            foreach (var name in required.EnumerateArray().Take(8))
            {
                if (name.ValueKind != JsonValueKind.String || name.GetString() is not { } key ||
                    !DraftEvidence.SafeName(key) || !properties.TryGetProperty(key, out var definition) ||
                    definition.ValueKind != JsonValueKind.Object) continue;
                if (!definition.TryGetProperty("const", out var literal))
                {
                    if (!definition.TryGetProperty("enum", out var values) ||
                        values.ValueKind != JsonValueKind.Array || values.GetArrayLength() != 1) continue;
                    literal = values[0];
                }
                if (literal.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Null) continue;
                var text = literal.ValueKind == JsonValueKind.String ? literal.GetString()! : literal.GetRawText();
                if (SafeValue(text)) checks.Add(new("jsonEquals", text, null, "$." + key));
            }
        }
        catch (JsonException) { return []; }
        return checks;
    }

    private static bool SafeValue(string text) => text.Length is > 0 and <= 128 &&
        !text.Any(char.IsControl) && !text.Contains("{{") && text == text.Trim();

    public static IReadOnlyList<ScenarioAssertion> Fields(ResponseSnapshot response)
    {
        var fields = new List<ScenarioAssertion>();
        if (response.Truncated || response.Body.Length > 262144) return fields;
        try
        {
            using var doc = JsonDocument.Parse(response.Body, new JsonDocumentOptions { MaxDepth = 32 });
            int remaining = 80;
            void Visit(JsonElement node, string path, int depth)
            {
                if (depth > 5 || --remaining < 0 || fields.Count >= 24) return;
                if (node.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in node.EnumerateObject().Take(40))
                        if (DraftEvidence.SafeName(p.Name)) Visit(p.Value, path + "." + p.Name, depth + 1);
                }
                else if (node.ValueKind == JsonValueKind.Array)
                {
                    if (node.GetArrayLength() > 0) Visit(node[0], path + "[0]", depth + 1);
                }
                else if (path != "$" && SafeValue(node.ToString()))
                    fields.Add(new("jsonEquals", node.ValueKind == JsonValueKind.String ? node.GetString()! : node.GetRawText(), null, path));
            }
            Visit(doc.RootElement, "$", 0);
        }
        catch (JsonException) { }
        return fields;
    }
}
