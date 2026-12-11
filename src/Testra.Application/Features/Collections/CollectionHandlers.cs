using System.Security.Cryptography;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Domain.Entities;
using Testra.Domain.Enums;

namespace Testra.Application.Features.Collections;

public sealed record GetCollectionsQuery(Guid WorkspaceId) : IRequest<Result<IReadOnlyList<CollectionTreeDto>>>;

public sealed class GetCollectionsHandler(ICollectionRepository collections)
    : IRequestHandler<GetCollectionsQuery, Result<IReadOnlyList<CollectionTreeDto>>>
{
    public async Task<Result<IReadOnlyList<CollectionTreeDto>>> HandleAsync(
        GetCollectionsQuery request,
        CancellationToken cancellationToken = default)
    {
        var items = await collections.GetAllAsync(request.WorkspaceId, cancellationToken);
        var trees = new List<CollectionTreeDto>();

        foreach (var collection in items)
        {
            var full = await collections.GetWithTreeAsync(collection.Id, cancellationToken)
                ?? collection;
            trees.Add(MapTree(full));
        }

        return Result.Success<IReadOnlyList<CollectionTreeDto>>(trees);
    }

    internal static CollectionTreeDto MapTree(Collection collection)
    {
        var rootFolders = collection.Folders
            .Where(f => f.ParentFolderId is null)
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Name)
            .Select(f => MapFolder(f, collection))
            .ToList();

        var rootRequests = collection.Requests
            .Where(r => r.FolderId is null)
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Name)
            .Select(MapRequestNode)
            .ToList();

        return new CollectionTreeDto(collection.Id, collection.Name, collection.Description, rootFolders, rootRequests);
    }

    private static FolderNodeDto MapFolder(Folder folder, Collection collection)
    {
        var children = collection.Folders
            .Where(f => f.ParentFolderId == folder.Id)
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Name)
            .Select(f => MapFolder(f, collection))
            .ToList();

        var requests = collection.Requests
            .Where(r => r.FolderId == folder.Id)
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Name)
            .Select(MapRequestNode)
            .ToList();

        return new FolderNodeDto(folder.Id, folder.Name, folder.ParentFolderId, children, requests);
    }

    private static RequestNodeDto MapRequestNode(ApiRequest request) =>
        new(request.Id, request.Name, request.Method, request.Url, request.FolderId);
}

public sealed record CreateCollectionCommand(Guid WorkspaceId, string Name, string? Description = null)
    : IRequest<Result<CollectionTreeDto>>;

public sealed class CreateCollectionHandler(ICollectionRepository collections)
    : IRequestHandler<CreateCollectionCommand, Result<CollectionTreeDto>>
{
    public async Task<Result<CollectionTreeDto>> HandleAsync(
        CreateCollectionCommand request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<CollectionTreeDto>("Collection name is required.");
        }

        var collection = new Collection
        {
            WorkspaceId = request.WorkspaceId,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? string.Empty
        };

        await collections.AddAsync(collection, cancellationToken);
        return Result.Success(GetCollectionsHandler.MapTree(collection));
    }
}

public sealed record RenameCollectionCommand(Guid Id, string Name) : IRequest<Result>;

public sealed class RenameCollectionHandler(ICollectionRepository collections)
    : IRequestHandler<RenameCollectionCommand, Result>
{
    public async Task<Result> HandleAsync(RenameCollectionCommand request, CancellationToken cancellationToken = default)
    {
        var collection = await collections.GetByIdAsync(request.Id, cancellationToken);
        if (collection is null)
        {
            return Result.Failure("Collection not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure("Collection name is required.");
        }

        collection.Name = request.Name.Trim();
        collection.Touch();
        await collections.UpdateAsync(collection, cancellationToken);
        return Result.Success();
    }
}

public sealed record DeleteCollectionCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteCollectionHandler(ICollectionRepository collections)
    : IRequestHandler<DeleteCollectionCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteCollectionCommand request, CancellationToken cancellationToken = default)
    {
        var collection = await collections.GetByIdAsync(request.Id, cancellationToken);
        if (collection is null)
        {
            return Result.Failure("Collection not found.");
        }

        await collections.DeleteAsync(request.Id, cancellationToken);
        return Result.Success();
    }
}

public sealed record CreateFolderCommand(Guid CollectionId, string Name, Guid? ParentFolderId = null)
    : IRequest<Result<FolderNodeDto>>;

public sealed class CreateFolderHandler(ICollectionRepository collections)
    : IRequestHandler<CreateFolderCommand, Result<FolderNodeDto>>
{
    public async Task<Result<FolderNodeDto>> HandleAsync(
        CreateFolderCommand request,
        CancellationToken cancellationToken = default)
    {
        var collection = await collections.GetByIdAsync(request.CollectionId, cancellationToken);
        if (collection is null)
        {
            return Result.Failure<FolderNodeDto>("Collection not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<FolderNodeDto>("Folder name is required.");
        }

        var folder = new Folder
        {
            CollectionId = request.CollectionId,
            ParentFolderId = request.ParentFolderId,
            Name = request.Name.Trim()
        };

        await collections.AddFolderAsync(folder, cancellationToken);
        return Result.Success(new FolderNodeDto(folder.Id, folder.Name, folder.ParentFolderId, [], []));
    }
}

public sealed record RenameFolderCommand(Guid Id, string Name) : IRequest<Result>;

public sealed class RenameFolderHandler(ICollectionRepository collections)
    : IRequestHandler<RenameFolderCommand, Result>
{
    public async Task<Result> HandleAsync(RenameFolderCommand request, CancellationToken cancellationToken = default)
    {
        var folder = await collections.GetFolderAsync(request.Id, cancellationToken);
        if (folder is null)
        {
            return Result.Failure("Folder not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure("Folder name is required.");
        }

        folder.Name = request.Name.Trim();
        folder.Touch();
        await collections.UpdateFolderAsync(folder, cancellationToken);
        return Result.Success();
    }
}

public sealed record DeleteFolderCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteFolderHandler(ICollectionRepository collections)
    : IRequestHandler<DeleteFolderCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteFolderCommand request, CancellationToken cancellationToken = default)
    {
        var folder = await collections.GetFolderAsync(request.Id, cancellationToken);
        if (folder is null)
        {
            return Result.Failure("Folder not found.");
        }

        await collections.DeleteFolderAsync(request.Id, cancellationToken);
        return Result.Success();
    }
}

public sealed record CreateRequestCommand(
    Guid CollectionId,
    Guid? FolderId,
    string Name,
    HttpMethodType Method = HttpMethodType.Get,
    string Url = "") : IRequest<Result<RequestDetailDto>>;

public sealed class CreateRequestHandler(ICollectionRepository collections)
    : IRequestHandler<CreateRequestCommand, Result<RequestDetailDto>>
{
    public async Task<Result<RequestDetailDto>> HandleAsync(
        CreateRequestCommand request,
        CancellationToken cancellationToken = default)
    {
        var collection = await collections.GetByIdAsync(request.CollectionId, cancellationToken);
        if (collection is null)
        {
            return Result.Failure<RequestDetailDto>("Collection not found.");
        }

        var apiRequest = new ApiRequest
        {
            CollectionId = request.CollectionId,
            FolderId = request.FolderId,
            Name = string.IsNullOrWhiteSpace(request.Name) ? "New Request" : request.Name.Trim(),
            Method = request.Method,
            Url = request.Url
        };

        await collections.AddRequestAsync(apiRequest, cancellationToken);
        return Result.Success(RequestMapping.ToDetail(apiRequest));
    }
}

public sealed record GetRequestQuery(Guid Id) : IRequest<Result<RequestDetailDto>>;

public sealed class GetRequestHandler(ICollectionRepository collections, ISecretProtector secrets)
    : IRequestHandler<GetRequestQuery, Result<RequestDetailDto>>
{
    public async Task<Result<RequestDetailDto>> HandleAsync(
        GetRequestQuery request,
        CancellationToken cancellationToken = default)
    {
        var apiRequest = await collections.GetRequestAsync(request.Id, cancellationToken);
        if (apiRequest is null)
        {
            return Result.Failure<RequestDetailDto>("Request not found.");
        }

        try
        {
            var auth = RequestCredentialStorage.Unprotect(apiRequest.Auth, secrets);
            return Result.Success(RequestMapping.ToDetail(apiRequest) with { Auth = auth });
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return Result.Failure<RequestDetailDto>("The request credentials could not be unlocked by this user.");
        }
    }
}

public sealed record SaveRequestCommand(
    Guid Id,
    string Name,
    HttpMethodType Method,
    string Url,
    IReadOnlyList<Domain.ValueObjects.KeyValuePairItem> QueryParams,
    IReadOnlyList<Domain.ValueObjects.KeyValuePairItem> Headers,
    Domain.ValueObjects.RequestBody Body,
    Domain.ValueObjects.RequestAuth Auth,
    Guid? FolderId) : IRequest<Result<RequestDetailDto>>;

public sealed class SaveRequestHandler(ICollectionRepository collections, ISecretProtector secrets)
    : IRequestHandler<SaveRequestCommand, Result<RequestDetailDto>>
{
    public async Task<Result<RequestDetailDto>> HandleAsync(
        SaveRequestCommand request,
        CancellationToken cancellationToken = default)
    {
        var apiRequest = await collections.GetRequestAsync(request.Id, cancellationToken);
        if (apiRequest is null)
        {
            return Result.Failure<RequestDetailDto>("Request not found.");
        }

        apiRequest.Name = string.IsNullOrWhiteSpace(request.Name) ? apiRequest.Name : request.Name.Trim();
        apiRequest.Method = request.Method;
        apiRequest.Url = request.Url ?? string.Empty;
        apiRequest.QueryParams = request.QueryParams.ToList();
        apiRequest.Headers = request.Headers.ToList();
        apiRequest.Body = request.Body;
        apiRequest.Auth = RequestCredentialStorage.Protect(request.Auth, secrets);
        apiRequest.FolderId = request.FolderId;
        apiRequest.Touch();

        await collections.UpdateRequestAsync(apiRequest, cancellationToken);
        return Result.Success(RequestMapping.ToDetail(apiRequest) with { Auth = request.Auth.Clone() });
    }
}

public sealed record DeleteRequestCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteRequestHandler(ICollectionRepository collections)
    : IRequestHandler<DeleteRequestCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteRequestCommand request, CancellationToken cancellationToken = default)
    {
        var apiRequest = await collections.GetRequestAsync(request.Id, cancellationToken);
        if (apiRequest is null)
        {
            return Result.Failure("Request not found.");
        }

        await collections.DeleteRequestAsync(request.Id, cancellationToken);
        return Result.Success();
    }
}

public sealed record RenameRequestCommand(Guid Id, string Name) : IRequest<Result>;

public sealed class RenameRequestHandler(ICollectionRepository collections)
    : IRequestHandler<RenameRequestCommand, Result>
{
    public async Task<Result> HandleAsync(RenameRequestCommand request, CancellationToken cancellationToken = default)
    {
        var apiRequest = await collections.GetRequestAsync(request.Id, cancellationToken);
        if (apiRequest is null)
        {
            return Result.Failure("Request not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure("Request name is required.");
        }

        apiRequest.Name = request.Name.Trim();
        apiRequest.Touch();
        await collections.UpdateRequestAsync(apiRequest, cancellationToken);
        return Result.Success();
    }
}

internal static class RequestMapping
{
    public static RequestDetailDto ToDetail(ApiRequest request) => new(
        request.Id,
        request.CollectionId,
        request.FolderId,
        request.Name,
        request.Method,
        request.Url,
        request.QueryParams,
        request.Headers,
        request.Body,
        request.Auth);
}
