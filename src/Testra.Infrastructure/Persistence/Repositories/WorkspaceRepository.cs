using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.Persistence;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence.Repositories;

public sealed class WorkspaceRepository(TestraDbContext db) : IWorkspaceRepository
{
    public async Task<Workspace> GetDefaultAsync(CancellationToken cancellationToken = default)
    {
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.IsDefault, cancellationToken);
        if (workspace is not null)
        {
            return workspace;
        }

        workspace = new Workspace { Name = "Local Workspace", IsDefault = true };
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync(cancellationToken);
        return workspace;
    }

    public async Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken = default)
    {
        db.Workspaces.Update(workspace);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AppSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await db.Settings.FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = new AppSettings();
        db.Settings.Add(settings);
        await db.SaveChangesAsync(cancellationToken);
        return settings;
    }

    public async Task SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        db.Settings.Update(settings);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Variable>> GetGlobalVariablesAsync(
        Guid workspaceId,
        CancellationToken cancellationToken = default) =>
        await db.Variables.AsNoTracking()
            .Where(v => v.WorkspaceId == workspaceId && v.EnvironmentId == null && v.CollectionId == null)
            .ToListAsync(cancellationToken);
}
