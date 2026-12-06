using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class Collection : AuditableEntity
{
    public Guid WorkspaceId { get; set; }

    public string Name { get; set; } = "New Collection";

    public string Description { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public List<Folder> Folders { get; set; } = [];

    public List<ApiRequest> Requests { get; set; } = [];

    public List<Variable> Variables { get; set; } = [];
}
