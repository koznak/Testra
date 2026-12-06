using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class Variable : AuditableEntity
{
    public Guid? EnvironmentId { get; set; }

    public Guid? CollectionId { get; set; }

    public Guid? WorkspaceId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;

    public bool IsSecret { get; set; }
}
