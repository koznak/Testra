using Testra.Domain.Entities;
using EnvironmentEntity = Testra.Domain.Entities.Environment;

namespace Testra.Application.Abstractions.Persistence;

public interface IEnvironmentRepository
{
    Task<IReadOnlyList<EnvironmentEntity>> GetAllAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<EnvironmentEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(EnvironmentEntity environment, CancellationToken cancellationToken = default);

    Task UpdateAsync(EnvironmentEntity environment, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
