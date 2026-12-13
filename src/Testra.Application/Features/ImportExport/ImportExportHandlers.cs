using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;

namespace Testra.Application.Features.ImportExport;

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
