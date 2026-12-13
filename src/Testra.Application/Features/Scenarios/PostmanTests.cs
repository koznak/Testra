using System.Text.Json;
using System.Text.Json.Serialization;
using Testra.Application.Abstractions.Security;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Scenarios;

public sealed class PostmanTests
{
    public List<ScenarioAssertion> Assertions { get; init; } = [];
    public List<ScenarioCapture> Captures { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    public List<string> UnsupportedEvents { get; init; } = [];

    [JsonIgnore]
    public bool HasContent => Assertions.Count + Captures.Count + Warnings.Count > 0;

    [JsonIgnore]
    public string Summary => $"{Assertions.Count} checks, {Captures.Count} captures" +
        (Warnings.Count == 0 ? "" : " · Review required: " + string.Join(", ", Warnings));

    public static PostmanTests? Read(RequestBody body, ISecretProtector secrets) =>
        body.ProtectedPostmanTests is { } value
            ? JsonSerializer.Deserialize<PostmanTests>(secrets.Unprotect(value)) : null;
}
