using Testra.Domain.Enums;

namespace Testra.Domain.ValueObjects;

public sealed class RequestAuth
{
    public AuthType Type { get; set; } = AuthType.None;

    public string? OAuthProfile { get; set; }

    public string BearerToken { get; set; } = string.Empty;

    public string BasicUsername { get; set; } = string.Empty;

    public string BasicPassword { get; set; } = string.Empty;

    public string ApiKeyName { get; set; } = "X-Api-Key";

    public string ApiKeyValue { get; set; } = string.Empty;

    public ApiKeyLocation ApiKeyLocation { get; set; } = ApiKeyLocation.Header;

    public RequestAuth Clone() => new()
    {
        Type = Type,
        OAuthProfile = OAuthProfile,
        BearerToken = BearerToken,
        BasicUsername = BasicUsername,
        BasicPassword = BasicPassword,
        ApiKeyName = ApiKeyName,
        ApiKeyValue = ApiKeyValue,
        ApiKeyLocation = ApiKeyLocation
    };
}
