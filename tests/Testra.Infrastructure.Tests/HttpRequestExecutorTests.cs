using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Testra.Application.Abstractions.Http;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;
using Testra.Infrastructure.Http;

namespace Testra.Infrastructure.Tests;

public class HttpRequestExecutorTests
{
    [Fact]
    public async Task ExecuteAsync_ReturnsStatusAndBody_FromLocalListener()
    {
        var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{GetFreePort()}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        var serverTask = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            var buffer = """{"hello":"testra"}"""u8.ToArray();
            context.Response.StatusCode = 201;
            context.Response.StatusDescription = "Created";
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(buffer);
            context.Response.Close();
        });

        try
        {
            var factory = new TestHttpClientFactory();
            var executor = new HttpRequestExecutor(factory, NullLogger<HttpRequestExecutor>.Instance);

            var result = await executor.ExecuteAsync(new HttpExecutionRequest
            {
                Method = HttpMethodType.Get,
                Url = prefix + "demo",
                Headers = [],
                Body = new RequestBody(),
                TimeoutSeconds = 10,
                ValidateSsl = true,
                MaxResponseBodyBytes = 1_000_000
            });

            result.Succeeded.Should().BeTrue();
            result.StatusCode.Should().Be(201);
            result.Body.Should().Contain("testra");
            await serverTask;
        }
        finally
        {
            listener.Stop();
            listener.Close();
        }
    }

    [Fact]
    public async Task ExecuteAsync_Fails_ForInvalidUrl()
    {
        var executor = new HttpRequestExecutor(new TestHttpClientFactory(), NullLogger<HttpRequestExecutor>.Instance);
        var result = await executor.ExecuteAsync(new HttpExecutionRequest
        {
            Method = HttpMethodType.Get,
            Url = "not-a-url",
            Headers = [],
            Body = new RequestBody()
        });

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(false, 302)]
    [InlineData(true, 204)]
    public async Task ExecuteAsync_HonorsRedirectSetting(bool followRedirects, int expectedStatus)
    {
        using var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{GetFreePort()}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        var serverTask = Task.Run(async () =>
        {
            var first = await listener.GetContextAsync();
            first.Response.Redirect(prefix + "target");
            first.Response.Close();
            if (followRedirects)
            {
                var target = await listener.GetContextAsync();
                target.Response.StatusCode = 204;
                target.Response.Close();
            }
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure();
        await using var provider = services.BuildServiceProvider();
        var executor = provider.GetRequiredService<IHttpRequestExecutor>();

        var result = await executor.ExecuteAsync(new HttpExecutionRequest
        {
            Method = HttpMethodType.Get,
            Url = prefix,
            Headers = [],
            Body = new RequestBody(),
            TimeoutSeconds = 10,
            ValidateSsl = true,
            FollowRedirects = followRedirects,
            MaxResponseBodyBytes = 1024
        });

        result.StatusCode.Should().Be(expectedStatus);
        await serverTask.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static int GetFreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed class TestHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new HttpClientHandler
        {
            AllowAutoRedirect = true
        });
    }
}
