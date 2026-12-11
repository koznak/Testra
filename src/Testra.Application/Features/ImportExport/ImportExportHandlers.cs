using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;

namespace Testra.Application.Features.ImportExport;

public sealed record ImportPostmanCollectionCommand(Guid WorkspaceId, string Json)
    : IRequest<Result<CollectionTreeDto>>;

public sealed class ImportPostmanCollectionHandler(
    ICollectionImporter importer,
    ICollectionRepository collections,
    ISecretProtector secrets)
    : IRequestHandler<ImportPostmanCollectionCommand, Result<CollectionTreeDto>>
{
    public async Task<Result<CollectionTreeDto>> HandleAsync(
        ImportPostmanCollectionCommand request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Json))
        {
            return Result.Failure<CollectionTreeDto>("Import JSON is empty.");
        }

        try
        {
            var collection = await importer.ImportPostmanV21Async(request.Json, request.WorkspaceId, cancellationToken);
            foreach (var apiRequest in collection.Requests)
            {
                apiRequest.Auth = RequestCredentialStorage.Protect(apiRequest.Auth, secrets);
            }

            await collections.AddAsync(collection, cancellationToken);

            foreach (var folder in collection.Folders)
            {
                await collections.AddFolderAsync(folder, cancellationToken);
            }

            foreach (var apiRequest in collection.Requests)
            {
                await collections.AddRequestAsync(apiRequest, cancellationToken);
            }

            var tree = await collections.GetWithTreeAsync(collection.Id, cancellationToken) ?? collection;
            return Result.Success(GetCollectionsHandler.MapTree(tree));
        }
        catch (Exception ex)
        {
            return Result.Failure<CollectionTreeDto>($"Import failed: {ex.Message}");
        }
    }
}

public sealed record ExportPostmanCollectionCommand(Guid CollectionId)
    : IRequest<Result<string>>;

public sealed class ExportPostmanCollectionHandler(
    ICollectionRepository collections,
    ICollectionExporter exporter)
    : IRequestHandler<ExportPostmanCollectionCommand, Result<string>>
{
    public async Task<Result<string>> HandleAsync(
        ExportPostmanCollectionCommand request,
        CancellationToken cancellationToken = default)
    {
        var collection = await collections.GetWithTreeAsync(request.CollectionId, cancellationToken);
        if (collection is null)
        {
            return Result.Failure<string>("Collection not found.");
        }

        var json = await exporter.ExportPostmanV21Async(collection, cancellationToken);
        return Result.Success(json);
    }
}
