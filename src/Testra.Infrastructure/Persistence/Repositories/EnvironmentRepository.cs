using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.Persistence;
using Testra.Domain.Entities;
using EnvironmentEntity = Testra.Domain.Entities.Environment;

namespace Testra.Infrastructure.Persistence.Repositories;

public sealed class EnvironmentRepository(TestraDbContext db) : IEnvironmentRepository
{
    public async Task<IReadOnlyList<EnvironmentEntity>> GetAllAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var environments = await db.Environments.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId)
            .OrderBy(e => e.Name)
            .ToListAsync(cancellationToken);

        var ids = environments.Select(e => e.Id).ToList();
        var variables = await db.Variables.AsNoTracking()
            .Where(v => v.EnvironmentId != null && ids.Contains(v.EnvironmentId.Value))
            .ToListAsync(cancellationToken);

        foreach (var environment in environments)
        {
            environment.Variables = variables.Where(v => v.EnvironmentId == environment.Id).ToList();
        }

        return environments;
    }

    public async Task<EnvironmentEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var environment = await db.Environments.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (environment is null)
        {
            return null;
        }

        environment.Variables = await db.Variables.AsNoTracking()
            .Where(v => v.EnvironmentId == id)
            .ToListAsync(cancellationToken);

        return environment;
    }

    public async Task AddAsync(EnvironmentEntity environment, CancellationToken cancellationToken = default)
    {
        db.Environments.Add(environment);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(EnvironmentEntity environment, CancellationToken cancellationToken = default)
    {
        var existingVars = await db.Variables.Where(v => v.EnvironmentId == environment.Id).ToListAsync(cancellationToken);
        db.Variables.RemoveRange(existingVars);

        foreach (var variable in environment.Variables)
        {
            variable.EnvironmentId = environment.Id;
            if (variable.Id == Guid.Empty)
            {
                variable.Id = Guid.NewGuid();
            }

            db.Variables.Add(variable);
        }

        db.Environments.Update(environment);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await db.Variables.Where(v => v.EnvironmentId == id).ExecuteDeleteAsync(cancellationToken);
        await db.Environments.Where(e => e.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
