using System.Security.Cryptography;
using System.Text;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;

namespace Testra.Infrastructure.Security;

/// <summary>
/// Cross-platform secret protector: DPAPI on Windows, AES key file elsewhere.
/// </summary>
public sealed class LocalSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "Testra.v1.LocalSecrets"u8.ToArray();
    private readonly byte[] _aesKey;

    public LocalSecretProtector(IAppDataPathProvider paths)
    {
        _aesKey = LoadOrCreateKey(Path.Combine(paths.GetRootPath(), "secrets.key"));
    }

    public string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return plainText;
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(plainText);
                var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
                return "dpapi:" + Convert.ToBase64String(protectedBytes);
            }
            catch (PlatformNotSupportedException)
            {
                // fall through to AES
            }
            catch (CryptographicException)
            {
                // fall through to AES
            }
        }

        return "aes:" + EncryptAes(plainText);
    }

    public string Unprotect(string protectedText)
    {
        if (string.IsNullOrEmpty(protectedText))
        {
            return protectedText;
        }

        if (protectedText.StartsWith("dpapi:", StringComparison.Ordinal))
        {
            var payload = protectedText["dpapi:".Length..];
            try
            {
                var bytes = Convert.FromBase64String(payload);
                var plain = ProtectedData.Unprotect(bytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch
            {
                return UnprotectLegacy(payload);
            }
        }

        if (protectedText.StartsWith("aes:", StringComparison.Ordinal))
        {
            return DecryptAes(protectedText["aes:".Length..]);
        }

        return UnprotectLegacy(protectedText);
    }

    private string EncryptAes(string plainText)
    {
        using var aes = Aes.Create();
        aes.Key = _aesKey;
        aes.GenerateIV();
        using var encryptor = aes.CreateEncryptor();
        var plain = Encoding.UTF8.GetBytes(plainText);
        var cipher = encryptor.TransformFinalBlock(plain, 0, plain.Length);
        var combined = new byte[aes.IV.Length + cipher.Length];
        Buffer.BlockCopy(aes.IV, 0, combined, 0, aes.IV.Length);
        Buffer.BlockCopy(cipher, 0, combined, aes.IV.Length, cipher.Length);
        return Convert.ToBase64String(combined);
    }

    private string DecryptAes(string payload)
    {
        try
        {
            var combined = Convert.FromBase64String(payload);
            using var aes = Aes.Create();
            aes.Key = _aesKey;
            var iv = new byte[aes.BlockSize / 8];
            var cipher = new byte[combined.Length - iv.Length];
            Buffer.BlockCopy(combined, 0, iv, 0, iv.Length);
            Buffer.BlockCopy(combined, iv.Length, cipher, 0, cipher.Length);
            aes.IV = iv;
            using var decryptor = aes.CreateDecryptor();
            var plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return payload;
        }
    }

    private static string UnprotectLegacy(string protectedText)
    {
        try
        {
            var bytes = Convert.FromBase64String(protectedText);
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    var plain = ProtectedData.Unprotect(bytes, Entropy, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(plain);
                }
            }
            catch
            {
                // not DPAPI
            }

            return Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException)
        {
            return protectedText;
        }
    }

    private static byte[] LoadOrCreateKey(string path)
    {
        if (File.Exists(path))
        {
            return Convert.FromBase64String(File.ReadAllText(path).Trim());
        }

        var key = RandomNumberGenerator.GetBytes(32);
        File.WriteAllText(path, Convert.ToBase64String(key));
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
        catch
        {
            // best effort
        }

        return key;
    }
}
