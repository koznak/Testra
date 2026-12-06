using Testra.Domain.Entities;

namespace Testra.Application.Abstractions.Persistence;

public interface IWorkspaceRepository
{
    Task<Workspace> GetDefaultAsync(CancellationToken cancellationToken = default);

    Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken = default);

    Task<AppSettings> GetSettingsAsync(CancellationToken cancellationToken = default);

    Task SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Variable>> GetGlobalVariablesAsync(Guid workspaceId, CancellationToken cancellationToken = default);
}
