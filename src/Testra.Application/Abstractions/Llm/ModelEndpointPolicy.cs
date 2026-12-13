namespace Testra.Application.Abstractions.Llm;

public sealed class ModelEndpointPolicy
{
    private readonly HashSet<string>? _origins;

    public ModelEndpointPolicy(string? allowedOrigins)
    {
        if (allowedOrigins is null) return;
        _origins = new(StringComparer.OrdinalIgnoreCase);
        foreach (var item in allowedOrigins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (TryRead(item, out var uri) && uri!.AbsolutePath == "/")
                _origins.Add(uri.GetLeftPart(UriPartial.Authority));
    }

    private static bool TryRead(string endpoint, out Uri? uri) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out uri) && uri.Scheme is "http" or "https" &&
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    public bool Allows(string endpoint) => TryRead(endpoint, out var uri)
        && (_origins is null || _origins.Contains(uri!.GetLeftPart(UriPartial.Authority)));
}
