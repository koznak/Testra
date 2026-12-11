using System.Net;
using Testra.Application.Abstractions.System;
using Testra.Infrastructure.Security;

namespace Testra.Infrastructure.Tests;

public sealed class OAuthTokensTests
{
    [Fact]
    public async Task ClientCredentialsAreCachedAndBoundToAConfiguredOrigin()
    {
        var directory = Directory.CreateTempSubdirectory();
        using var http = new TokenEndpoint();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "oauth-profiles.json"), """
                {"profiles":{"test":{"grant":"client_credentials","clientId":"client",
                "tokenEndpoint":"https://issuer.example/token","origins":["https://api.example"],
                "secretEnvironmentVariable":"TESTRA_OAUTH_TEST_SECRET"}}}
                """);
            Environment.SetEnvironmentVariable("TESTRA_OAUTH_TEST_SECRET", "fixture-secret");
            var provider = new OAuthTokens(http, new Paths(directory.FullName));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider.GetAsync("test", null, new Uri("https://other.example"), false, default));
            Assert.Equal(0, http.Calls);
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal("fixture", await provider.GetAsync("test", null,
                    new Uri("https://api.example/resource"), false, default));
            }
            Assert.Equal(1, http.Calls);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TESTRA_OAUTH_TEST_SECRET", null);
            directory.Delete(recursive: true);
        }
    }

    private sealed class TokenEndpoint : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal("issuer.example", request.RequestUri!.Host);
            Assert.Contains("grant_type=client_credentials", await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"fixture","token_type":"Bearer","expires_in":3600}""")
            };
        }
    }

    private sealed record Paths(string Root) : IAppDataPathProvider
    {
        public string GetRootPath() => Root;
        public string GetDatabasePath() => Path.Combine(Root, "test.db");
        public string GetLogsPath() => Root;
        public string GetExportsPath() => Root;
    }
}
