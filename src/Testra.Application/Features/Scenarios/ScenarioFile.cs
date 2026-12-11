using System.Text.Json;
using System.Text.Json.Serialization;
using Testra.Application.Common;

namespace Testra.Application.Features.Scenarios;

public static class ScenarioFile
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Write(ScenarioPlan plan) =>
        JsonSerializer.Serialize(new { version = 1, plan.Steps }, Options);

    public static Result<ScenarioPlan> Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("version", out var version) ||
                version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out var number) || number != 1)
            {
                return Result.Failure<ScenarioPlan>("Unsupported scenario file version.");
            }

            var parsed = ScenarioPlanParser.Parse(json);
            if (!parsed.Succeeded || parsed.Value is null)
            {
                return Result.Failure<ScenarioPlan>(parsed.Error ?? "Invalid scenario file.");
            }

            return parsed.Value.Truncated
                ? Result.Failure<ScenarioPlan>($"Scenario files can contain up to {ScenarioPlanParser.MaxSteps} steps.")
                : Result.Success(parsed.Value.Plan);
        }
        catch (JsonException)
        {
            return Result.Failure<ScenarioPlan>("Invalid scenario JSON.");
        }
    }
}
