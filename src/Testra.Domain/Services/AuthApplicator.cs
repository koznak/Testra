using System.Text;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Domain.Services;

public sealed class AuthApplicator
{
    public void Apply(
        RequestAuth auth,
        IList<KeyValuePairItem> headers,
        IList<KeyValuePairItem> queryParams)
    {
        switch (auth.Type)
        {
            case AuthType.Bearer when !string.IsNullOrWhiteSpace(auth.BearerToken):
                UpsertHeader(headers, "Authorization", $"Bearer {auth.BearerToken}");
                break;

            case AuthType.Basic:
                var credentials = Convert.ToBase64String(
                    Encoding.UTF8.GetBytes($"{auth.BasicUsername}:{auth.BasicPassword}"));
                UpsertHeader(headers, "Authorization", $"Basic {credentials}");
                break;

            case AuthType.ApiKey when !string.IsNullOrWhiteSpace(auth.ApiKeyName):
                if (auth.ApiKeyLocation == ApiKeyLocation.Query)
                {
                    Upsert(queryParams, auth.ApiKeyName, auth.ApiKeyValue);
                }
                else
                {
                    UpsertHeader(headers, auth.ApiKeyName, auth.ApiKeyValue);
                }

                break;
        }
    }

    private static void UpsertHeader(IList<KeyValuePairItem> headers, string key, string value)
    {
        var existing = headers.FirstOrDefault(h =>
            h.Enabled && string.Equals(h.Key, key, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            headers.Add(new KeyValuePairItem { Key = key, Value = value, Enabled = true });
        }
        else
        {
            existing.Value = value;
        }
    }

    private static void Upsert(IList<KeyValuePairItem> items, string key, string value)
    {
        var existing = items.FirstOrDefault(h =>
            h.Enabled && string.Equals(h.Key, key, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            items.Add(new KeyValuePairItem { Key = key, Value = value, Enabled = true });
        }
        else
        {
            existing.Value = value;
        }
    }
}
