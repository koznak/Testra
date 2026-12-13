using System.Text.Json;

namespace Testra.Application.Abstractions.Llm;

// Host-supplied workspace rules can narrow global permissions. Model content cannot change them.
public sealed class WorkspaceAiPolicy
{
    public sealed record Rule(bool Enabled = true, bool AllowEdits = true, bool AllowGeneratedWrites = true,
        string? ModelOrigins = null);

    private readonly Dictionary<Guid, Rule> _rules;
    public WorkspaceAiPolicy(string? json)
    {
        try
        {
            _rules = string.IsNullOrWhiteSpace(json) ? [] :
                JsonSerializer.Deserialize<Dictionary<Guid, Rule>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    UnmappedMemberHandling = global::System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
                }) ?? throw new JsonException();
            if (_rules.Values.Any(r => r is null)) throw new JsonException();
        }
        catch (JsonException)
        {
            _rules = [];
            Invalid = true;
        }
    }

    public bool Invalid { get; }
    public Rule For(Guid workspace) => Invalid ? new(false, false, false) : _rules.GetValueOrDefault(workspace) ?? new();
    public bool CanShare(Guid workspace, string endpoint) => For(workspace) is { Enabled: true } rule &&
        new ModelEndpointPolicy(rule.ModelOrigins).Allows(endpoint);
}
