using Testra.Domain.Common;

namespace Testra.Domain.Entities;

public sealed class Environment : AuditableEntity
{
    public Guid WorkspaceId { get; set; }

    public string Name { get; set; } = "New Environment";

    public List<Variable> Variables { get; set; } = [];
}
