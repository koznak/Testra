using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;
using Testra.Domain.Entities;

namespace Testra.Application.Features.ImportExport;

public sealed record ImportOpenApiCommand(Guid WorkspaceId, OpenApiImport Document,
    IReadOnlySet<Guid> SelectedOperations, string? OAuthProfile) : IRequest<Result<CollectionTreeDto>>;

public sealed class ImportOpenApiHandler(ICollectionRepository repository)
    : IRequestHandler<ImportOpenApiCommand, Result<CollectionTreeDto>>
{
    public async Task<Result<CollectionTreeDto>> HandleAsync(ImportOpenApiCommand command, CancellationToken token = default)
    {
        var collection = new Collection { WorkspaceId = command.WorkspaceId, Name = command.Document.Title };
        if (command.Document.Server.Length > 0)
        {
            collection.Variables.Add(new Variable
            {
                CollectionId = collection.Id, Key = "baseUrl", Value = command.Document.Server, IsEnabled = true
            });
        }

        foreach (var group in command.Document.Operations.Where(o => command.SelectedOperations.Contains(o.Request.Id))
            .GroupBy(o => o.Tag))
        {
            var folder = new Folder { Name = group.Key, CollectionId = collection.Id };
            collection.Folders.Add(folder);
            foreach (var operation in group)
            {
                var request = operation.Request.CloneDraft();
                request.CollectionId = collection.Id;
                request.FolderId = folder.Id;
                request.Auth.OAuthProfile = command.OAuthProfile;
                collection.Requests.Add(request);
            }
        }

        if (collection.Requests.Count == 0)
        {
            return Result.Failure<CollectionTreeDto>("Select at least one OpenAPI operation.");
        }

        await repository.AddWithTreeAsync(collection, token);
        return Result.Success(GetCollectionsHandler.MapTree(collection));
    }
}
