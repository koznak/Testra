namespace Testra.Application.Abstractions.Llm;

/// <summary>
/// One completion against an OpenAI-compatible chat endpoint.
/// The API key is plaintext for the duration of the call and must not be logged.
/// </summary>
public interface ILanguageModelClient
{
    Task<string> CompleteAsync(
        string baseUrl,
        string model,
        string? apiKey,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken = default);
}
