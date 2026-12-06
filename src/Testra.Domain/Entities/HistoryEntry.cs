using Testra.Domain.Common;
using Testra.Domain.Enums;

namespace Testra.Domain.Entities;

public sealed class HistoryEntry : Entity
{
    public Guid WorkspaceId { get; set; }

    public Guid? RequestId { get; set; }

    public string RequestName { get; set; } = string.Empty;

    public HttpMethodType Method { get; set; }

    public string Url { get; set; } = string.Empty;

    public string RequestSnapshotJson { get; set; } = "{}";

    public int? StatusCode { get; set; }

    public string? StatusReason { get; set; }

    public long DurationMs { get; set; }

    public long ResponseSizeBytes { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset ExecutedAt { get; set; } = DateTimeOffset.UtcNow;
}
