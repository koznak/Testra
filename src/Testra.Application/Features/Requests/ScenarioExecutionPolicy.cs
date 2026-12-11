namespace Testra.Application.Features.Requests;

public sealed class ScenarioExecutionPolicy(string? allowedHosts)
{
    private readonly HashSet<string> _hosts = new(
        (allowedHosts ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
        StringComparer.OrdinalIgnoreCase);

    public bool RestrictsHosts => allowedHosts is not null;

    public bool Allows(string resolvedUrl) =>
        Uri.TryCreate(resolvedUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" &&
        uri.UserInfo.Length == 0 &&
        uri.HostNameType != UriHostNameType.Unknown &&
        (!RestrictsHosts || _hosts.Contains(uri.IdnHost));
}
