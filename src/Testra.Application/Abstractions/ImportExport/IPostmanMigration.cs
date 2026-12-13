namespace Testra.Application.Abstractions.ImportExport;

public interface IPostmanMigration
{
    Task<string> PreviewAsync(Guid workspace, IEnumerable<string> documents, CancellationToken token = default);
    Task CommitAsync(CancellationToken token = default);
}
