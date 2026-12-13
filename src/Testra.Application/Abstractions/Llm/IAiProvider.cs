namespace Testra.Application.Abstractions.Llm;

public sealed record AiCapabilities(bool Streaming);
public sealed record AiRequest(string Endpoint, string Model, string SystemPrompt, string UserPrompt, bool Stream = false, int TimeoutSeconds = 90)
{
    public override string ToString() => "AI request (content hidden)";
}

public sealed record AiDelta(string Text)
{
    public override string ToString() => "AI delta (content hidden)";
}

public sealed record AiCompletion(string Text, int? InputTokens = null, int? OutputTokens = null)
{
    public override string ToString() => "AI completion (content hidden)";
}

public interface IAiProvider
{
    AiCapabilities Capabilities { get; }

    // Deltas are for display only. Only a completed result can be parsed as a proposal.
    Task<AiCompletion> CompleteAsync(AiRequest request, string? apiKey,
        IProgress<AiDelta>? progress, CancellationToken cancellationToken);
}

public sealed class ChatCompletionAdapter(ILanguageModelClient client) : IAiProvider
{
    public AiCapabilities Capabilities { get; } = new(false);

    public async Task<AiCompletion> CompleteAsync(AiRequest request, string? apiKey,
        IProgress<AiDelta>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reply = await client.CompleteAsync(request.Endpoint, request.Model, apiKey,
            request.SystemPrompt, request.UserPrompt, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new AiCompletion(reply);
    }
}

public sealed record AiRollout(bool Assistant = true, bool ShareVariableNames = true,
    bool WorkflowEditor = false, bool ExternalTools = false)
{
    public static AiRollout Read(Func<string, string?> read)
    {
        bool Enabled(string name, bool fallback = false) => read("TESTRA_AI_" + name) switch
        {
            null => fallback,
            "1" => true,
            var value => bool.TryParse(value, out var enabled) && enabled
        };
        return new(Enabled("ASSISTANT", true), Enabled("VARIABLE_NAMES", true),
            Enabled("WORKFLOW_EDITOR"), Enabled("EXTERNAL_TOOLS"));
    }
}
