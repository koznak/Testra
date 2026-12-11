using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;

namespace Testra.Infrastructure.Security;

internal sealed class OAuthTokens(IHttpClientFactory clients, IAppDataPathProvider paths) : IOAuthTokens
{
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task ForgetAsync(string profile)
    {
        if (_sessions.TryGetValue(profile.Trim(), out var session))
        {
            await session.Lock.WaitAsync();
            try { session.Token = null; }
            finally { session.Lock.Release(); }
        }
    }

    public async Task<string?> GetAsync(string? profile, Guid? collectionId, Uri destination,
        bool interactive, CancellationToken cancellationToken)
    {
        if (profile?.Trim() == "-")
        {
            return null;
        }

        var file = Environment.GetEnvironmentVariable("TESTRA_OAUTH_PROFILES")
            ?? Path.Combine(paths.GetRootPath(), "oauth-profiles.json");
        try
        {
            if (string.IsNullOrWhiteSpace(profile) && collectionId is null)
            {
                return null;
            }

            if (!File.Exists(file) && string.IsNullOrWhiteSpace(profile))
            {
                return null;
            }

            await using var stream = File.OpenRead(file);
            var settings = await JsonSerializer.DeserializeAsync<Configuration>(stream, JsonOptions, cancellationToken)
                ?? throw new InvalidOperationException("OAuth profile configuration is empty.");
            if (string.IsNullOrWhiteSpace(profile) && collectionId is Guid id)
            {
                settings.CollectionDefaults?.TryGetValue(id, out profile);
            }

            if (string.IsNullOrWhiteSpace(profile))
            {
                return null;
            }

            profile = profile.Trim();
            if (settings.Profiles is null || !settings.Profiles.TryGetValue(profile, out var config) || config is null)
            {
                throw new InvalidOperationException("The requested OAuth profile is missing.");
            }

            if (destination.Scheme != Uri.UriSchemeHttps || destination.UserInfo.Length != 0 ||
                config.Origins is null || !config.Origins.Any(origin => string.Equals(origin, destination.GetLeftPart(UriPartial.Authority),
                    StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("This API origin is outside the OAuth profile's approved HTTPS origins.");
            }

            if (string.IsNullOrWhiteSpace(config.ClientId))
                throw new InvalidOperationException("The OAuth profile needs a client ID.");

            var tokenEndpoint = HttpsEndpoint(config.TokenEndpoint);
            var session = _sessions.GetOrAdd(profile, _ => new Session());
            await session.Lock.WaitAsync(cancellationToken);
            try
            {
                var identity = JsonSerializer.Serialize(config);
                if (session.Identity != identity)
                {
                    session.Identity = identity;
                    session.Token = null;
                }

                if (session.Token is { } cached && cached.ExpiresAt > DateTimeOffset.UtcNow.AddSeconds(20))
                {
                    return cached.Access;
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                var form = new Dictionary<string, string> { ["client_id"] = config.ClientId };
                if (config.Scope is { Length: > 0 })
                {
                    form["scope"] = config.Scope;
                }

                switch (config.Grant)
                {
                    case "client_credentials":
                        form["grant_type"] = config.Grant;
                        var secret = config.SecretEnvironmentVariable is { Length: > 0 } variable
                            ? Environment.GetEnvironmentVariable(variable)
                            : null;
                        if (string.IsNullOrEmpty(secret))
                        {
                            throw new InvalidOperationException("Set the OAuth profile's client secret environment variable.");
                        }
                        form["client_secret"] = secret;
                        break;
                    case "authorization_code" when session.Token?.Refresh is { Length: > 0 } refresh:
                        form["grant_type"] = "refresh_token";
                        form["refresh_token"] = refresh;
                        break;
                    case "authorization_code" when interactive:
                        await AuthorizeAsync(HttpsEndpoint(config.AuthorizationEndpoint), form, timeout.Token);
                        break;
                    default:
                        throw new InvalidOperationException("Use a Client Credentials profile for unattended runs or sign in from the desktop.");
                }

                using var client = clients.CreateClient("Testra.Secure.NoRedirects");
                using var content = new FormUrlEncodedContent(form);
                using var response = await client.PostAsync(tokenEndpoint, content, timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    session.Token = null;
                    throw new InvalidOperationException("The OAuth provider rejected the token request. Check the profile and sign in again if needed.");
                }

                using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
                var root = payload.RootElement;
                var access = root.GetProperty("access_token").GetString();
                if (string.IsNullOrWhiteSpace(access) || access.Any(char.IsWhiteSpace) ||
                    !string.Equals(root.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("The OAuth provider did not return a usable bearer token.");
                }

                var expires = root.TryGetProperty("expires_in", out var lifetime) && lifetime.TryGetInt32(out var seconds)
                    ? Math.Clamp(seconds, 0, 86400)
                    : 0;
                var nextRefresh = root.TryGetProperty("refresh_token", out var refreshed)
                    ? refreshed.GetString()
                    : session.Token?.Refresh;
                session.Token = new Token(access, nextRefresh, DateTimeOffset.UtcNow.AddSeconds(expires));
                return access;
            }
            finally
            {
                session.Lock.Release();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("The OAuth sign-in or token request timed out.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException
            or JsonException or KeyNotFoundException or HttpListenerException or System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException("OAuth could not load the profile or complete the provider exchange.");
        }
    }

    private static Uri HttpsEndpoint(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0
            ? uri
            : throw new InvalidOperationException("OAuth endpoints must be absolute HTTPS URLs without credentials or fragments.");

    private static async Task AuthorizeAsync(Uri endpoint, Dictionary<string, string> form, CancellationToken token)
    {
        var verifier = RandomUrlToken();
        var state = RandomUrlToken();
        var challenge = UrlToken(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var portProbe = new TcpListener(IPAddress.Loopback, 0);
        portProbe.Start();
        var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
        portProbe.Stop();
        var callback = $"http://127.0.0.1:{port}/callback/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(callback);
        listener.Start();
        var fields = new Dictionary<string, string>(form)
        {
            ["response_type"] = "code", ["redirect_uri"] = callback, ["state"] = state,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256"
        };
        var url = new UriBuilder(endpoint);
        var query = string.Join("&", fields.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));
        url.Query = string.IsNullOrEmpty(url.Query) ? query : $"{url.Query.TrimStart('?')}&{query}";
        using var browser = Process.Start(new ProcessStartInfo(url.Uri.AbsoluteUri) { UseShellExecute = true });

        while (true)
        {
            var request = await listener.GetContextAsync().WaitAsync(token);
            var isCallback = request.Request.HttpMethod == "GET" && request.Request.Url?.AbsolutePath == "/callback/" &&
                string.Equals(request.Request.QueryString["state"], state, StringComparison.Ordinal);
            var code = request.Request.QueryString["code"];
            var body = Encoding.UTF8.GetBytes(isCallback
                ? "Return to Testra to finish sign-in."
                : "Invalid OAuth callback.");
            request.Response.StatusCode = isCallback ? 200 : 400;
            request.Response.ContentType = "text/plain; charset=utf-8";
            request.Response.Headers["Cache-Control"] = "no-store";
            request.Response.Headers["Referrer-Policy"] = "no-referrer";
            request.Response.ContentLength64 = body.Length;
            await request.Response.OutputStream.WriteAsync(body, token);
            request.Response.Close();
            if (!isCallback)
            {
                continue;
            }

            if (string.IsNullOrEmpty(code) || request.Request.QueryString["error"] is not null)
            {
                throw new InvalidOperationException("OAuth authorization was declined or returned no code.");
            }

            form.Remove("scope");
            form["grant_type"] = "authorization_code";
            form["redirect_uri"] = callback;
            form["code_verifier"] = verifier;
            form["code"] = code;
            return;
        }
    }

    private static string RandomUrlToken() => UrlToken(RandomNumberGenerator.GetBytes(32));
    private static string UrlToken(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class Session
    {
        public SemaphoreSlim Lock { get; } = new(1);
        public string? Identity { get; set; }
        public Token? Token { get; set; }
    }

    private sealed record Token(string Access, string? Refresh, DateTimeOffset ExpiresAt);
    private sealed record Configuration(Dictionary<string, Profile> Profiles, Dictionary<Guid, string> CollectionDefaults);
    private sealed record Profile(string Grant, string ClientId, string TokenEndpoint, string[] Origins,
        string? AuthorizationEndpoint, string? Scope, string? SecretEnvironmentVariable);
}
