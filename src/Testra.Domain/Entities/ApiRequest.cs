using Testra.Domain.Common;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Domain.Entities;

public sealed class ApiRequest : AuditableEntity
{
    public Guid CollectionId { get; set; }

    public Guid? FolderId { get; set; }

    public string Name { get; set; } = "New Request";

    public HttpMethodType Method { get; set; } = HttpMethodType.Get;

    public string Url { get; set; } = string.Empty;

    public List<KeyValuePairItem> QueryParams { get; set; } = [];

    public List<KeyValuePairItem> Headers { get; set; } = [];

    public RequestBody Body { get; set; } = new();

    public RequestAuth Auth { get; set; } = new();

    public int SortOrder { get; set; }

    public ApiRequest CloneDraft(string? name = null) => new()
    {
        CollectionId = CollectionId,
        FolderId = FolderId,
        Name = name ?? Name,
        Method = Method,
        Url = Url,
        QueryParams = QueryParams.Select(x => x.Clone()).ToList(),
        Headers = Headers.Select(x => x.Clone()).ToList(),
        Body = Body.Clone(),
        Auth = Auth.Clone(),
        SortOrder = SortOrder
    };
}
