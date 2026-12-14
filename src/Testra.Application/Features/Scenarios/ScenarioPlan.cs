using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Scenarios;

public static class ScenarioAssertionKind
{
    public const string Status = "status";
    public const string StatusClass = "statusClass";
    public const string BodyContains = "bodyContains";
    public const string HeaderEquals = "headerEquals";
    public const string JsonEquals = "jsonEquals";
    public const string DurationUnder = "durationUnder";
}

public sealed record ScenarioAssertion(string Kind, string Expected, string? Name, string? Path);

public sealed record ScenarioCapture(string Path, string Name);

public sealed record ScenarioPair(string Key, string Value);

public sealed record ScenarioStep(
    string Name,
    HttpMethodType Method,
    string Url,
    IReadOnlyList<ScenarioPair> Query,
    IReadOnlyList<ScenarioPair> Headers,
    string Body,
    IReadOnlyList<ScenarioAssertion> Assertions,
    IReadOnlyList<ScenarioCapture> Captures,
    string? OAuthProfile = null, IReadOnlyList<ResponseContract>? ResponseContracts = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresApproval { get; init; }

    public RequestBody CreateRequestBody()
    {
        if (string.IsNullOrWhiteSpace(Body))
        {
            return new RequestBody { ResponseContracts = ResponseContracts?.ToList() ?? [] };
        }

        var contentType = Headers
            .FirstOrDefault(h => string.Equals(h.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
            ?.Value;
        var looksJson = contentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true ||
                        Body.TrimStart().StartsWith('{') ||
                        Body.TrimStart().StartsWith('[');
        return new RequestBody
        {
            Mode = looksJson ? BodyMode.Json : BodyMode.Raw,
            RawContent = Body,
            ResponseContracts = ResponseContracts?.ToList() ?? [],
            ContentType = string.IsNullOrWhiteSpace(contentType)
                ? (looksJson ? "application/json" : "text/plain")
                : contentType
        };
    }
}

public sealed record ScenarioPlan(IReadOnlyList<ScenarioStep> Steps);

public sealed record ParsedScenario(ScenarioPlan Plan, bool Truncated);

public sealed record AssertionOutcome(string Text, bool Passed, string? Expected = null, string? Actual = null)
{
    public bool HasComparison => Expected is not null && Actual is not null;
}

public sealed record ScenarioStepResultDto(
    string Name,
    string Method,
    string Url,
    int? StatusCode,
    long DurationMs,
    string BodyPreview,
    bool Passed,
    bool TransportFailed,
    IReadOnlyList<AssertionOutcome> Assertions)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public StepEvidence? Evidence { get; init; }
}

public sealed record ScenarioRunDto(IReadOnlyList<ScenarioStepResultDto> Steps, string Summary);

/// <summary>
/// One report from a running plan. <see cref="Result"/> is empty when the step starts
/// and filled when that step has been judged.
/// </summary>
public sealed record ScenarioStepUpdate(int Index, int Count, ScenarioStepResultDto? Result);

public sealed record DraftedScenario(ScenarioPlan Plan, string? Notice);
