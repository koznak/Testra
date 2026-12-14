using System.Text.Json;
using Testra.Application.Features.Responses;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Scenarios;

// A bounded snapshot. Do not retain a reference to the tab, raw body or auth configuration.
public sealed class DraftEvidence
{
    public Guid? RequestId { get; private init; }
    public string? Request { get; private init; }
    public string? Response { get; private init; }
    public string? Schema { get; private init; }

    public static DraftEvidence Capture(Guid? id, HttpMethodType method, string url,
        IReadOnlyList<ResponseContract> contracts, ResponseSnapshot? response)
    {
        var path = url.Length <= 2048 ? url.Split('?', '#')[0].Trim() : "";
        var usable = path.Length > 0 && !path.Contains('@') && !path.Any(char.IsControl);
        var request = usable ? $"{method.ToString().ToUpperInvariant()} {path}" : null;
        if (usable && contracts.Count != 0)
        {
            var statuses = contracts.Select(c => c.Status).Where(s => s.Length == 3 && s.All(char.IsAsciiDigit))
                .Distinct().Take(12);
            request += "\nDocumented response statuses: " + string.Join(", ", statuses);
        }
        return new()
        {
            RequestId = id,
            Request = request,
            Schema = DescribeContract(contracts),
            Response = response is null ? null : Describe(response)
        };
    }

    private static string? DescribeContract(IReadOnlyList<ResponseContract> contracts)
    {
        var contract = contracts.FirstOrDefault(c => c.Status.Length == 3 && c.Status.StartsWith('2')
            && c.Status.All(char.IsAsciiDigit) && c.Schema.Length is > 0 and <= 65536);
        if (contract is null) return null;
        try
        {
            using var document = JsonDocument.Parse(contract.Schema, new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
                return null;
            var fields = new List<string>();
            foreach (var property in properties.EnumerateObject().Take(32))
            {
                if (!SafeName(property.Name) || property.Value.ValueKind != JsonValueKind.Object ||
                    !property.Value.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String ||
                    type.GetString() is not ("string" or "number" or "integer" or "boolean" or "array" or "object" or "null"))
                    continue;
                fields.Add($"{property.Name} ({type.GetString()})");
            }
            return fields.Count == 0 ? null :
                $"Sample of documented top-level fields for {contract.Status}: {string.Join(", ", fields)}";
        }
        catch (JsonException) { return null; }
    }

    private static readonly string[] SensitiveNames =
        ["password", "authorization", "cookie", "secret", "token", "apikey", "api_key"];

    internal static bool SafeName(string key) => key.Length is > 0 and <= 40 && char.IsAsciiLetter(key[0])
        && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
        && !SensitiveNames
            .Any(term => key.Contains(term, StringComparison.OrdinalIgnoreCase));

    internal static string Describe(ResponseSnapshot response)
    {
        var prefix = $"Last response status {response.Status}. ";
        if (response.Truncated || response.Body.Length > 256 * 1024)
            return prefix + "Fields omitted (large or truncated body).";
        try
        {
            using var document = JsonDocument.Parse(response.Body, new JsonDocumentOptions { MaxDepth = 32 });
            var fields = new List<string>();
            var remaining = 40;
            void Visit(JsonElement node, string path, int depth)
            {
                if (remaining <= 0 || depth > 4) return;
                if (node.ValueKind == JsonValueKind.Array && node.GetArrayLength() > 0)
                    Visit(node[0], path + "[0]", depth + 1);
                if (node.ValueKind != JsonValueKind.Object) return;
                foreach (var property in node.EnumerateObject())
                {
                    if (--remaining < 0) break;
                    var key = property.Name;
                    if (!SafeName(key)) continue;
                    var field = path + "." + key;
                    fields.Add($"{field} ({property.Value.ValueKind switch
                    {
                        JsonValueKind.True or JsonValueKind.False => "Boolean",
                        var kind => kind.ToString()
                    }})");
                    Visit(property.Value, field, depth + 1);
                }
            }
            Visit(document.RootElement, "$", 0);
            return prefix + "Sampled JSON paths and types only. First array element, limited depth and fields.\n" +
                string.Join("\n", fields);
        }
        catch (JsonException)
        {
            return prefix + "Fields omitted (invalid or deeply nested JSON).";
        }
    }
}
