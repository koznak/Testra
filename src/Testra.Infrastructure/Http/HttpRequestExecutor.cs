using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Testra.Application.Abstractions.Http;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Infrastructure.Http;

public sealed class HttpRequestExecutor(IHttpClientFactory httpClientFactory, ILogger<HttpRequestExecutor> logger)
    : IHttpRequestExecutor
{
    private const string TruncationNotice = "\n\n/* Response truncated by Testra max body size limit */";
    public async Task<HttpExecutionResult> ExecuteAsync(
        HttpExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Url))
        {
            return Fail("URL is required.");
        }

        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Fail("URL must be an absolute http or https address.");
        }

        var clientName = request.ValidateSsl ? "Testra.Secure" : "Testra.Insecure";
        if (!request.FollowRedirects)
        {
            clientName += ".NoRedirects";
        }

        var client = httpClientFactory.CreateClient(clientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(request.TimeoutSeconds, 1, 600));

        using var message = new HttpRequestMessage(MapMethod(request.Method), uri);
        ApplyHeaders(message, request.Headers);
        ApplyBody(message, request.Body);

        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var response = await client.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            var headers = response.Headers
                .Concat(response.Content.Headers)
                .SelectMany(h => h.Value.Select(v => new KeyValuePairItem
                {
                    Key = h.Key,
                    Value = v,
                    Enabled = true
                }))
                .ToList();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            long total = 0;
            var truncated = false;

            // Reserve room for the truncation notice so the returned body never
            // exceeds the configured limit.
            var limit = Math.Max(0, request.MaxResponseBodyBytes - TruncationNotice.Length);

            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (read <= 0)
                {
                    break;
                }

                if (total + read > limit)
                {
                    var allowed = (int)Math.Max(0, limit - total);
                    if (allowed > 0)
                    {
                        await memory.WriteAsync(buffer.AsMemory(0, allowed), cancellationToken);
                        total += allowed;
                    }

                    truncated = true;
                    break;
                }

                await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                total += read;
            }

            stopwatch.Stop();

            // Decode only what was actually kept: copying a huge MemoryStream to an
            // array and then to a string would double the peak memory for no benefit.
            total = Math.Min(total, memory.Length);
            var bodyText = total == 0
                ? string.Empty
                : Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)total);

            if (truncated)
            {
                bodyText += TruncationNotice;
            }

            return new HttpExecutionResult
            {
                Succeeded = true,
                StatusCode = (int)response.StatusCode,
                StatusReason = response.ReasonPhrase,
                Headers = headers,
                Body = bodyText,
                ContentType = response.Content.Headers.ContentType?.ToString(),
                DurationMs = stopwatch.ElapsedMilliseconds,
                SizeBytes = total,
                BodyTruncated = truncated
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return Fail("Request cancelled.", stopwatch.ElapsedMilliseconds);
        }
        catch (TaskCanceledException)
        {
            stopwatch.Stop();
            return Fail("Request timed out.", stopwatch.ElapsedMilliseconds);
        }
        catch (HttpRequestException ex)
        {
            stopwatch.Stop();
            logger.LogWarning("HTTP request failed with {HttpRequestError}.", ex.HttpRequestError);
            return Fail(ex.Message, stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            logger.LogError("Unexpected HTTP execution error of type {ExceptionType}.", ex.GetType().Name);
            return Fail(ex.Message, stopwatch.ElapsedMilliseconds);
        }
    }

    private static HttpExecutionResult Fail(string message, long durationMs = 0) => new()
    {
        Succeeded = false,
        ErrorMessage = message,
        DurationMs = durationMs
    };

    private static global::System.Net.Http.HttpMethod MapMethod(HttpMethodType method) => method switch
    {
        HttpMethodType.Get => global::System.Net.Http.HttpMethod.Get,
        HttpMethodType.Post => global::System.Net.Http.HttpMethod.Post,
        HttpMethodType.Put => global::System.Net.Http.HttpMethod.Put,
        HttpMethodType.Patch => global::System.Net.Http.HttpMethod.Patch,
        HttpMethodType.Delete => global::System.Net.Http.HttpMethod.Delete,
        HttpMethodType.Head => global::System.Net.Http.HttpMethod.Head,
        HttpMethodType.Options => global::System.Net.Http.HttpMethod.Options,
        _ => global::System.Net.Http.HttpMethod.Get
    };

    private static void ApplyHeaders(HttpRequestMessage message, IReadOnlyList<KeyValuePairItem> headers)
    {
        foreach (var header in headers.Where(h => h.Enabled && !string.IsNullOrWhiteSpace(h.Key)))
        {
            if (string.Equals(header.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!message.Headers.TryAddWithoutValidation(header.Key, header.Value))
            {
                message.Content ??= new StringContent(string.Empty);
                message.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }
    }

    private static void ApplyBody(HttpRequestMessage message, RequestBody body)
    {
        if (body.Mode == BodyMode.None)
        {
            return;
        }

        if (body.Mode == BodyMode.FormUrlEncoded)
        {
            var pairs = body.FormUrlEncoded
                .Where(x => x.Enabled && !string.IsNullOrWhiteSpace(x.Key))
                .Select(x => new KeyValuePair<string, string>(x.Key, x.Value));
            message.Content = new FormUrlEncodedContent(pairs);
            return;
        }

        var contentType = body.Mode switch
        {
            BodyMode.Json => string.IsNullOrWhiteSpace(body.ContentType) ? "application/json" : body.ContentType,
            BodyMode.Xml => string.IsNullOrWhiteSpace(body.ContentType) ? "application/xml" : body.ContentType,
            _ => string.IsNullOrWhiteSpace(body.ContentType) ? "text/plain" : body.ContentType
        };

        message.Content = new StringContent(body.RawContent ?? string.Empty, Encoding.UTF8);
        message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
    }
}
