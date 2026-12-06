using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Testra.Application.Abstractions.Http;
using Testra.Application.Common;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;
using Testra.Infrastructure.Http;

namespace Testra.Infrastructure.Tests;

/// <summary>
/// Reproduces the "Not Responding" scenario: a multi-megabyte response body.
/// The executor must return it bounded by the configured limit, and the
/// formatter must hand the UI only a bounded preview.
/// </summary>
public class LargeResponseTests
{
    [Fact]
    public async Task LargeResponse_IsBoundedByConfiguredLimit_AndUiPreviewStaysSmall()
    {
        var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{GetFreePort()}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        // ~8 MB of JSON: the kind of payload that used to freeze text layout.
        const int items = 200_000;
        var payload = "[" + string.Join(',', Enumerable.Repeat("""{"k":"v"}""", items)) + "]";

        var serverTask = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(payload);
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        });

        try
        {
            var executor = new HttpRequestExecutor(new TestHttpClientFactory(), NullLogger<HttpRequestExecutor>.Instance);

            var result = await executor.ExecuteAsync(new HttpExecutionRequest
            {
                Method = HttpMethodType.Get,
                Url = prefix + "big",
                Headers = [],
                Body = new RequestBody(),
                TimeoutSeconds = 30,
                ValidateSsl = true,
                MaxResponseBodyBytes = 1_000_000
            });

            result.Succeeded.Should().BeTrue();
            result.Body.Length.Should().BeLessThanOrEqualTo(1_000_000,
                "the configured max body size caps what is decoded, including the truncation notice");
            result.BodyTruncated.Should().BeTrue();

            // What the UI would actually bind.
            var preview = ResponseBodyFormatter.Format(result.Body);

            preview.Text.Length.Should().BeLessThanOrEqualTo(ResponseBodyFormatter.DefaultPreviewLimit);
            preview.IsPartial.Should().BeTrue();
            preview.Note.Should().NotBeNullOrWhiteSpace();

            await serverTask;
        }
        finally
        {
            listener.Stop();
            listener.Close();
        }
    }

    [Fact]
    public async Task FullBody_IsPreservedForCopy_WhenPreviewIsCapped()
    {
        var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{GetFreePort()}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        var payload = new string('z', 400_000);

        var serverTask = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            context.Response.StatusCode = 200;
            await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(payload));
            context.Response.Close();
        });

        try
        {
            var executor = new HttpRequestExecutor(new TestHttpClientFactory(), NullLogger<HttpRequestExecutor>.Instance);
            var result = await executor.ExecuteAsync(new HttpExecutionRequest
            {
                Method = HttpMethodType.Get,
                Url = prefix + "mid",
                Headers = [],
                Body = new RequestBody(),
                TimeoutSeconds = 30,
                ValidateSsl = true,
                MaxResponseBodyBytes = 10_000_000
            });

            var preview = ResponseBodyFormatter.Format(result.Body);

            preview.Text.Length.Should().Be(ResponseBodyFormatter.DefaultPreviewLimit);
            result.Body.Length.Should().Be(payload.Length,
                "the full body is kept in memory so Copy stays lossless");
            result.BodyTruncated.Should().BeFalse();

            await serverTask;
        }
        finally
        {
            listener.Stop();
            listener.Close();
        }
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
