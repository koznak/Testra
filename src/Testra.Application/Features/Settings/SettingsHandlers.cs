using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Common;
using Testra.Application.DTOs;

namespace Testra.Application.Features.Settings;

public sealed record GetWorkspaceIdQuery : IRequest<Result<Guid>>;

public sealed class GetWorkspaceIdHandler(IWorkspaceRepository workspaces)
    : IRequestHandler<GetWorkspaceIdQuery, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(
        GetWorkspaceIdQuery request,
        CancellationToken cancellationToken = default)
    {
        var workspace = await workspaces.GetDefaultAsync(cancellationToken);
        return Result.Success(workspace.Id);
    }
}

public sealed record GetSettingsQuery : IRequest<Result<AppSettingsDto>>;

public sealed class GetSettingsHandler(IWorkspaceRepository workspaces, ISecretProtector secrets)
    : IRequestHandler<GetSettingsQuery, Result<AppSettingsDto>>
{
    public async Task<Result<AppSettingsDto>> HandleAsync(
        GetSettingsQuery request,
        CancellationToken cancellationToken = default)
    {
        var settings = await workspaces.GetSettingsAsync(cancellationToken);
        return Result.Success(Map(settings, secrets));
    }

    internal static AppSettingsDto Map(Domain.Entities.AppSettings settings, ISecretProtector secrets) =>
        new(
            settings.Theme,
            settings.RequestTimeoutSeconds,
            settings.ValidateSsl,
            settings.MaxResponseBodyBytes,
            settings.FollowRedirects,
            settings.LlmBaseUrl,
            settings.LlmModel,
            UnprotectKey(settings.LlmApiKeyProtected, secrets),
            settings.StartupView, settings.LlmStreaming, settings.LlmTimeoutSeconds);

    private static string UnprotectKey(string protectedKey, ISecretProtector secrets)
    {
        if (string.IsNullOrEmpty(protectedKey))
        {
            return string.Empty;
        }

        try
        {
            return secrets.Unprotect(protectedKey);
        }
        catch
        {
            return string.Empty;
        }
    }
}

public sealed record SaveSettingsCommand(
    string Theme,
    int RequestTimeoutSeconds,
    bool ValidateSsl,
    long MaxResponseBodyBytes,
    bool FollowRedirects,
    string LlmBaseUrl,
    string LlmModel,
    string LlmApiKey,
    string StartupView = "Scenario", bool LlmStreaming = false, int LlmTimeoutSeconds = 90) : IRequest<Result<AppSettingsDto>>;

public sealed class SaveSettingsHandler(IWorkspaceRepository workspaces, ISecretProtector secrets)
    : IRequestHandler<SaveSettingsCommand, Result<AppSettingsDto>>
{
    public async Task<Result<AppSettingsDto>> HandleAsync(
        SaveSettingsCommand request,
        CancellationToken cancellationToken = default)
    {
        if (request.RequestTimeoutSeconds is < 1 or > 600)
        {
            return Result.Failure<AppSettingsDto>("Timeout must be between 1 and 600 seconds.");
        }

        if (request.MaxResponseBodyBytes is < 1024 or > 100L * 1024 * 1024)
        {
            return Result.Failure<AppSettingsDto>("Max response body must be between 1 KB and 100 MB.");
        }

        var baseUrl = (request.LlmBaseUrl ?? string.Empty).Trim();
        if (baseUrl.Length > 0 && !IsHttpUrl(baseUrl))
        {
            return Result.Failure<AppSettingsDto>("Model base URL must be an absolute http or https address.");
        }

        var settings = await workspaces.GetSettingsAsync(cancellationToken);
        settings.Theme = string.IsNullOrWhiteSpace(request.Theme) ? "Dark" : request.Theme;
        settings.StartupView = request.StartupView is "Request" or "Home" or "Resume" ? request.StartupView : "Scenario";
        settings.RequestTimeoutSeconds = request.RequestTimeoutSeconds;
        settings.ValidateSsl = request.ValidateSsl;
        settings.MaxResponseBodyBytes = request.MaxResponseBodyBytes;
        settings.FollowRedirects = request.FollowRedirects;
        if (request.LlmTimeoutSeconds is < 1 or > 600)
            return Result.Failure<AppSettingsDto>("Model timeout must be between 1 and 600 seconds.");
        settings.LlmStreaming = request.LlmStreaming;
        settings.LlmTimeoutSeconds = request.LlmTimeoutSeconds;
        settings.LlmBaseUrl = baseUrl;
        settings.LlmModel = (request.LlmModel ?? string.Empty).Trim();
        settings.LlmApiKeyProtected = secrets.Protect(request.LlmApiKey ?? string.Empty);

        await workspaces.SaveSettingsAsync(settings, cancellationToken);

        return Result.Success(GetSettingsHandler.Map(settings, secrets));
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
