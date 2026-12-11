using Testra.Application.Features.Scenarios;
using Testra.Domain.Entities;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Abstractions.ImportExport;

public interface IOpenApiImporter
{
    OpenApiImport Read(string source);
}

public sealed record OpenApiImport(string Title, string Server, IReadOnlyList<OpenApiOperation> Operations);
public sealed record OpenApiOperation(string Tag, ApiRequest Request);

public interface IResponseContractValidator
{
    AssertionOutcome Validate(IReadOnlyList<ResponseContract> contracts, int? status, string? mediaType,
        string body, bool truncated);
}
