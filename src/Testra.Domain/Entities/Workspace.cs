using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class Workspace : AuditableEntity
{
    public string Name { get; set; } = "Local Workspace";

    public bool IsDefault { get; set; } = true;

    public Guid? ActiveEnvironmentId { get; set; }
}
