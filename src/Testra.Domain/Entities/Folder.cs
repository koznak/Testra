using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class Folder : AuditableEntity
{
    public Guid CollectionId { get; set; }

    public Guid? ParentFolderId { get; set; }

    public string Name { get; set; } = "New Folder";

    public int SortOrder { get; set; }

    public List<Folder> Children { get; set; } = [];

    public List<ApiRequest> Requests { get; set; } = [];
}
