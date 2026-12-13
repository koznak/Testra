using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class AppSettings : Entity
{
    public string Theme { get; set; } = "Dark";

    public string StartupView { get; set; } = "Scenario";

    public int RequestTimeoutSeconds { get; set; } = 30;

    public bool ValidateSsl { get; set; } = true;

    /// <summary>
    /// Largest response body retained. This is intentionally modest: the body is
    /// decoded into a string for display, and very large payloads are both slow to
    /// render and a memory risk in a desktop client.
    /// </summary>
    public long MaxResponseBodyBytes { get; set; } = 2 * 1024 * 1024;

    public bool FollowRedirects { get; set; } = true;

    public string DefaultHeadersJson { get; set; } = "[]";

    /// <summary>OpenAI-compatible root, such as https://api.openai.com/v1 or a local Ollama server. Empty until the user sets one.</summary>
    public string LlmBaseUrl { get; set; } = string.Empty;

    public bool LlmStreaming { get; set; }
    public int LlmTimeoutSeconds { get; set; } = 90;
    public string LlmModel { get; set; } = string.Empty;

    /// <summary>Protected with <c>ISecretProtector</c>. Empty when the endpoint does not need a key.</summary>
    public string LlmApiKeyProtected { get; set; } = string.Empty;
}
