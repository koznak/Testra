using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class AppSettings : Entity
{
    public string Theme { get; set; } = "Dark";

    public int RequestTimeoutSeconds { get; set; } = 30;

    public bool ValidateSsl { get; set; } = true;

    public long MaxResponseBodyBytes { get; set; } = 10 * 1024 * 1024;

    public bool FollowRedirects { get; set; } = true;

    public string DefaultHeadersJson { get; set; } = "[]";
}
