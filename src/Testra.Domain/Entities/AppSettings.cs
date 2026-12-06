using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class AppSettings : Entity
{
    public string Theme { get; set; } = "Dark";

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
}
