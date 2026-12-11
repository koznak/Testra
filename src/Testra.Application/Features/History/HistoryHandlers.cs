using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Common;
using Testra.Application.DTOs;

namespace Testra.Application.Features.History;

public sealed record GetHistoryQuery(Guid WorkspaceId, int Take = 100, int Skip = 0)
    : IRequest<Result<IReadOnlyList<HistoryItemDto>>>;

public sealed class GetHistoryHandler(IHistoryRepository history)
    : IRequestHandler<GetHistoryQuery, Result<IReadOnlyList<HistoryItemDto>>>
{
    public async Task<Result<IReadOnlyList<HistoryItemDto>>> HandleAsync(
        GetHistoryQuery request,
        CancellationToken cancellationToken = default)
    {
        var items = await history.GetRecentAsync(request.WorkspaceId, request.Take, cancellationToken, request.Skip);
        var dtos = items.Select(h => new HistoryItemDto(
            h.Id,
            h.RequestName,
            h.Method,
            h.Url,
            h.StatusCode,
            h.DurationMs,
            h.ResponseSizeBytes,
            h.ErrorMessage,
            h.ExecutedAt,
            h.RequestSnapshotJson)).ToList();

        return Result.Success<IReadOnlyList<HistoryItemDto>>(dtos);
    }
}

public sealed record ClearHistoryCommand(Guid WorkspaceId) : IRequest<Result>;

public sealed class ClearHistoryHandler(IHistoryRepository history)
    : IRequestHandler<ClearHistoryCommand, Result>
{
    public async Task<Result> HandleAsync(ClearHistoryCommand request, CancellationToken cancellationToken = default)
    {
        await history.ClearAsync(request.WorkspaceId, cancellationToken);
        return Result.Success();
    }
}

public sealed record GetHistoryItemQuery(Guid Id) : IRequest<Result<HistoryItemDto>>;

public sealed class GetHistoryItemHandler(IHistoryRepository history)
    : IRequestHandler<GetHistoryItemQuery, Result<HistoryItemDto>>
{
    public async Task<Result<HistoryItemDto>> HandleAsync(
        GetHistoryItemQuery request,
        CancellationToken cancellationToken = default)
    {
        var item = await history.GetByIdAsync(request.Id, cancellationToken);
        if (item is null)
        {
            return Result.Failure<HistoryItemDto>("History item not found.");
        }

        return Result.Success(new HistoryItemDto(
            item.Id,
            item.RequestName,
            item.Method,
            item.Url,
            item.StatusCode,
            item.DurationMs,
            item.ResponseSizeBytes,
            item.ErrorMessage,
            item.ExecutedAt,
            item.RequestSnapshotJson));
    }
}
