using Testra.Domain.Entities;

namespace Testra.Application.Abstractions.ImportExport;

public interface ICollectionImporter
{
    Task<Collection> ImportPostmanV21Async(string json, Guid workspaceId, CancellationToken cancellationToken = default);
}

public interface ICollectionExporter
{
    Task<string> ExportPostmanV21Async(Collection collection, CancellationToken cancellationToken = default);
}
