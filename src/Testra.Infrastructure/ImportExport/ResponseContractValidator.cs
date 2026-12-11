using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Features.Scenarios;
using Testra.Domain.ValueObjects;

namespace Testra.Infrastructure.ImportExport;

public sealed class ResponseContractValidator : IResponseContractValidator
{
    public AssertionOutcome Validate(IReadOnlyList<ResponseContract> contracts, int? status, string? mediaType,
        string body, bool truncated)
    {
        var contentType = mediaType?.Split(';')[0].Trim();
        var candidates = contracts.Where(item => item is not null && MatchesStatus(item.Status, status))
            .GroupBy(item => item.Status.Length == 3 && char.IsDigit(item.Status[1]) ? 0 : item.Status == "default" ? 2 : 1)
            .OrderBy(group => group.Key).FirstOrDefault();
        var contract = candidates?.FirstOrDefault(item => string.Equals(item.MediaType, contentType, StringComparison.OrdinalIgnoreCase));
        if (contract is null)
            return new("OpenAPI response contract", false, "Documented status and content type", $"{status} {contentType}".Trim());
        if (truncated)
            return new("OpenAPI response contract", false, "Complete JSON", "Response was truncated");

        try
        {
            using var schemaDocument = JsonDocument.Parse(contract.Schema);
            if (HasReferences(schemaDocument.RootElement))
                return new("OpenAPI response contract", false, "Self-contained schema", "Unsupported schema reference");
            var schema = JsonSchema.FromText(contract.Schema);
            var results = schema.Evaluate(JsonNode.Parse(body), new EvaluationOptions { OutputFormat = OutputFormat.List });
            if (results.IsValid)
                return new("OpenAPI response contract passed", true);
            var error = results.Details.FirstOrDefault(detail => detail.Errors?.Count > 0) ?? results;
            var details = error.Errors?.Values.FirstOrDefault() ?? "Response did not match the schema.";
            return new($"OpenAPI response contract at #{error.InstanceLocation}", false, details, "Schema mismatch");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or JsonSchemaException)
        {
            return new("OpenAPI response contract", false, "Valid schema and complete JSON", "Unreadable response or schema");
        }
    }

    private static bool MatchesStatus(string value, int? status) =>
        value == status?.ToString(System.Globalization.CultureInfo.InvariantCulture) || value == "default" ||
        (status.HasValue && value.Length == 3 && value.EndsWith("XX", StringComparison.OrdinalIgnoreCase) &&
            value[0] == '0' + status.Value / 100);

    private static bool HasReferences(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().Any(p =>
            p.Name is "$ref" or "$dynamicRef" or "$recursiveRef" or "$schema" || HasReferences(p.Value)),
        JsonValueKind.Array => value.EnumerateArray().Any(HasReferences),
        _ => false
    };
}
