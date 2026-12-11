namespace Testra.Application.Features.Requests;

public sealed class ScenarioExecutionPolicy(string? allowedHosts, string? confirmationHosts = null)
{
    private readonly HashSet<string> _hosts = ParseHosts(allowedHosts);
    private readonly HashSet<string> _confirmationHosts = ParseHosts(confirmationHosts);

    private static HashSet<string> ParseHosts(string? hosts) => new(
        (hosts ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
        StringComparer.OrdinalIgnoreCase);

    public bool RestrictsHosts => allowedHosts is not null;

    public bool RequiresConfirmation(string host) => _confirmationHosts.Contains(host);

    public bool ControlsRedirects => RestrictsHosts || _confirmationHosts.Count > 0;

    public bool Allows(string resolvedUrl) =>
        Uri.TryCreate(resolvedUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" &&
        uri.UserInfo.Length == 0 &&
        uri.HostNameType != UriHostNameType.Unknown &&
        (!RestrictsHosts || _hosts.Contains(uri.IdnHost));
}
