using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Testra.Application.Abstractions.Llm;

namespace Testra.Infrastructure.Llm;

public sealed class OpenAiCompatibleLanguageModelClient(
    IHttpClientFactory httpClientFactory,
    ILogger<OpenAiCompatibleLanguageModelClient> logger, ModelEndpointPolicy policy) : ILanguageModelClient, IAiProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task<string> CompleteAsync(
        string baseUrl,
        string model,
        string? apiKey,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken = default) =>
        (await CompleteAsync(new AiRequest(baseUrl, model, systemPrompt, userPrompt), apiKey, null, cancellationToken)).Text;

    public AiCapabilities Capabilities { get; } = new(true);

    public async Task<AiCompletion> CompleteAsync(AiRequest request, string? apiKey,
        IProgress<AiDelta>? progress, CancellationToken cancellationToken)
    {
        if (request.TimeoutSeconds is < 1 or > 600) throw new ArgumentOutOfRangeException(nameof(request));
        if (!policy.Allows(request.Endpoint)) throw new InvalidOperationException("The model endpoint is invalid or blocked by policy.");
        var endpoint = BuildEndpoint(request.Endpoint);
        var payload = new Dictionary<string, object>
        {
            ["model"] = request.Model,
            ["temperature"] = 0,
            ["messages"] = new[]
            {
                new { role = "system", content = request.SystemPrompt },
                new { role = "user", content = request.UserPrompt }
            }
        };
        if (request.Stream) payload["stream"] = true;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(request.TimeoutSeconds));

        using var client = httpClientFactory.CreateClient("Testra.Model");
        client.Timeout = Timeout.InfiniteTimeSpan;
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Model endpoint returned {StatusCode}.", (int)response.StatusCode);
                throw new InvalidOperationException($"The model endpoint returned {(int)response.StatusCode}.");
            }

            if (response.Content.Headers.ContentType?.MediaType?.Equals("text/event-stream", StringComparison.OrdinalIgnoreCase) == true)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                return await ChatStream.ReadAsync(stream, progress, timeout.Token).ConfigureAwait(false);
            }

            await response.Content.LoadIntoBufferAsync(1024 * 1024, timeout.Token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false));
            var root = document.RootElement;
            var choice = root.GetProperty("choices")[0];
            ChatStream.CheckFinish(choice);
            var text = choice.GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(text)) throw new JsonException();
            var usage = ChatStream.Usage(root);
            return new(text, usage.Input, usage.Output);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The model did not respond within {request.TimeoutSeconds} seconds.");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Model request failed with {HttpRequestError}.", ex.HttpRequestError);
            throw new InvalidOperationException("Could not reach the model endpoint or the response was too large.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new InvalidOperationException("The model returned an invalid or incomplete response.");
        }
    }

    internal static string BuildEndpoint(string baseUrl)
    {
        var root = baseUrl.Trim().TrimEnd('/');
        return root.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? root
            : root + "/chat/completions";
    }
}
