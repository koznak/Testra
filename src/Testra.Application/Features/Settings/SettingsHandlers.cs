using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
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

public sealed class GetSettingsHandler(IWorkspaceRepository workspaces)
    : IRequestHandler<GetSettingsQuery, Result<AppSettingsDto>>
{
    public async Task<Result<AppSettingsDto>> HandleAsync(
        GetSettingsQuery request,
        CancellationToken cancellationToken = default)
    {
        var settings = await workspaces.GetSettingsAsync(cancellationToken);
        return Result.Success(new AppSettingsDto(
            settings.Theme,
            settings.RequestTimeoutSeconds,
            settings.ValidateSsl,
            settings.MaxResponseBodyBytes,
            settings.FollowRedirects));
    }
}

public sealed record SaveSettingsCommand(
    string Theme,
    int RequestTimeoutSeconds,
    bool ValidateSsl,
    long MaxResponseBodyBytes,
    bool FollowRedirects) : IRequest<Result<AppSettingsDto>>;

public sealed class SaveSettingsHandler(IWorkspaceRepository workspaces)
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

        var settings = await workspaces.GetSettingsAsync(cancellationToken);
        settings.Theme = string.IsNullOrWhiteSpace(request.Theme) ? "Dark" : request.Theme;
        settings.RequestTimeoutSeconds = request.RequestTimeoutSeconds;
        settings.ValidateSsl = request.ValidateSsl;
        settings.MaxResponseBodyBytes = request.MaxResponseBodyBytes;
        settings.FollowRedirects = request.FollowRedirects;

        await workspaces.SaveSettingsAsync(settings, cancellationToken);

        return Result.Success(new AppSettingsDto(
            settings.Theme,
            settings.RequestTimeoutSeconds,
            settings.ValidateSsl,
            settings.MaxResponseBodyBytes,
            settings.FollowRedirects));
    }
}
