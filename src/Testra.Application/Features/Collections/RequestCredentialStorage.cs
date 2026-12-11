using Testra.Application.Abstractions.Security;
using Testra.Domain.Services;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Collections;

internal static class RequestCredentialStorage
{
    private const string Prefix = "testra-credential:v1:";

    public static RequestAuth Protect(RequestAuth auth, ISecretProtector protector) =>
        Transform(auth, value => string.IsNullOrEmpty(value) || VariableResolver.IsReference(value)
            ? value ?? string.Empty
            : Prefix + protector.Protect(value));

    public static RequestAuth Unprotect(RequestAuth auth, ISecretProtector protector) =>
        Transform(auth, value => value?.StartsWith(Prefix, StringComparison.Ordinal) == true
            ? protector.Unprotect(value[Prefix.Length..])
            : value ?? string.Empty);

    private static RequestAuth Transform(RequestAuth auth, Func<string, string> transform)
    {
        var copy = auth.Clone();
        copy.BearerToken = transform(copy.BearerToken);
        copy.BasicUsername = transform(copy.BasicUsername);
        copy.BasicPassword = transform(copy.BasicPassword);
        copy.ApiKeyValue = transform(copy.ApiKeyValue);
        return copy;
    }
}
