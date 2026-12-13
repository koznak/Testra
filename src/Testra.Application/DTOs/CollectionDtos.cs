using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Application.DTOs;

public sealed record CollectionTreeDto(
    Guid Id,
    string Name,
    string Description,
    IReadOnlyList<FolderNodeDto> Folders,
    IReadOnlyList<RequestNodeDto> Requests);

public sealed record FolderNodeDto(
    Guid Id,
    string Name,
    Guid? ParentFolderId,
    IReadOnlyList<FolderNodeDto> Children,
    IReadOnlyList<RequestNodeDto> Requests);

public sealed record RequestNodeDto(
    Guid Id,
    string Name,
    HttpMethodType Method,
    string Url,
    Guid? FolderId);

public sealed record RequestDetailDto(
    Guid Id,
    Guid CollectionId,
    Guid? FolderId,
    string Name,
    HttpMethodType Method,
    string Url,
    IReadOnlyList<KeyValuePairItem> QueryParams,
    IReadOnlyList<KeyValuePairItem> Headers,
    RequestBody Body,
    RequestAuth Auth);

public sealed record EnvironmentDto(
    Guid Id,
    string Name,
    IReadOnlyList<VariableDto> Variables);

public sealed record VariableDto(
    Guid Id,
    string Key,
    string Value,
    bool IsEnabled,
    bool IsSecret);

public sealed record HistoryItemDto(
    Guid Id,
    string RequestName,
    HttpMethodType Method,
    string Url,
    int? StatusCode,
    long DurationMs,
    long ResponseSizeBytes,
    string? ErrorMessage,
    DateTimeOffset ExecutedAt,
    string RequestSnapshotJson);

public sealed record SendRequestResultDto(
    bool Succeeded,
    int? StatusCode,
    string? StatusReason,
    IReadOnlyList<KeyValuePairItem> Headers,
    string Body,
    string? ContentType,
    long DurationMs,
    long SizeBytes,
    string? ErrorMessage,
    bool BodyTruncated,
    Guid? HistoryId, Testra.Application.Features.Scenarios.AssertionOutcome? ContractOutcome = null);

public sealed record AppSettingsDto(
    string Theme,
    int RequestTimeoutSeconds,
    bool ValidateSsl,
    long MaxResponseBodyBytes,
    bool FollowRedirects,
    string LlmBaseUrl,
    string LlmModel,
    string LlmApiKey,
    string StartupView = "Scenario", bool LlmStreaming = false, int LlmTimeoutSeconds = 90);
