using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Testra.Application.Abstractions.Llm;

namespace Testra.Infrastructure.Llm;

public sealed class OpenAiCompatibleLanguageModelClient(
    IHttpClientFactory httpClientFactory,
    ILogger<OpenAiCompatibleLanguageModelClient> logger) : ILanguageModelClient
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
        CancellationToken cancellationToken = default)
    {
        var endpoint = BuildEndpoint(baseUrl);
        var payload = JsonSerializer.Serialize(new
        {
            model,
            temperature = 0,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        }, JsonOptions);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));

        var client = httpClientFactory.CreateClient("Testra.Secure");
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(message, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("The model did not respond within 90 seconds.");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Model request failed with {HttpRequestError}.", ex.HttpRequestError);
            throw new InvalidOperationException($"Could not reach the model endpoint. {ex.Message}");
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Model endpoint returned {StatusCode}.", (int)response.StatusCode);
                var detail = Trim(body);
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(detail)
                        ? $"The model endpoint returned {(int)response.StatusCode}."
                        : $"The model endpoint returned {(int)response.StatusCode}. {detail}");
            }

            try
            {
                using var document = JsonDocument.Parse(body);
                var content = document.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content");
                var text = content.ValueKind == JsonValueKind.String ? content.GetString() : content.GetRawText();
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new InvalidOperationException("The model response had no message text.");
                }

                return text;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception)
            {
                throw new InvalidOperationException("The model response had no message text.");
            }
        }
    }

    internal static string BuildEndpoint(string baseUrl)
    {
        var root = baseUrl.Trim().TrimEnd('/');
        return root.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? root
            : root + "/chat/completions";
    }

    private static string Trim(string body)
    {
        var compact = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return compact.Length <= 300 ? compact : compact[..300];
    }
}
