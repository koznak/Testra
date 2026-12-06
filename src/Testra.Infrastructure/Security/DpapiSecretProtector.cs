using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Testra.Application.Abstractions.Security;

namespace Testra.Infrastructure.Security;

/// <summary>
/// Windows DPAPI protector for v1. Future platforms can swap via ISecretProtector.
/// Falls back to reversible Base64 when DPAPI is unavailable (e.g. unit tests on non-Windows).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "Testra.v1.LocalSecrets"u8.ToArray();

    public string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return plainText;
        }

        try
        {
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }
        catch (PlatformNotSupportedException)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText));
        }
        catch (CryptographicException)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText));
        }
    }

    public string Unprotect(string protectedText)
    {
        if (string.IsNullOrEmpty(protectedText))
        {
            return protectedText;
        }

        try
        {
            var bytes = Convert.FromBase64String(protectedText);
            try
            {
                var plain = ProtectedData.Unprotect(bytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (CryptographicException)
            {
                return Encoding.UTF8.GetString(bytes);
            }
            catch (PlatformNotSupportedException)
            {
                return Encoding.UTF8.GetString(bytes);
            }
        }
        catch (FormatException)
        {
            return protectedText;
        }
    }
}
