using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Abstractions.Http;

public interface IHttpRequestExecutor
{
    Task<HttpExecutionResult> ExecuteAsync(HttpExecutionRequest request, CancellationToken cancellationToken = default);
}

public sealed class HttpExecutionRequest
{
    public required HttpMethodType Method { get; init; }

    public required string Url { get; init; }

    public required IReadOnlyList<KeyValuePairItem> Headers { get; init; }

    public required RequestBody Body { get; init; }

    public int TimeoutSeconds { get; init; } = 30;

    public bool ValidateSsl { get; init; } = true;

    public bool FollowRedirects { get; init; } = true;

    public long MaxResponseBodyBytes { get; init; } = 10 * 1024 * 1024;
}

public sealed class HttpExecutionResult
{
    public bool Succeeded { get; init; }

    public int? StatusCode { get; init; }

    public string? StatusReason { get; init; }

    public IReadOnlyList<KeyValuePairItem> Headers { get; init; } = [];

    public string Body { get; init; } = string.Empty;

    public string? ContentType { get; init; }

    public long DurationMs { get; init; }

    public long SizeBytes { get; init; }

    public string? ErrorMessage { get; init; }

    public bool BodyTruncated { get; init; }
}
