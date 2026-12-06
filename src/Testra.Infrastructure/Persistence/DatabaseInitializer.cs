using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence;

public sealed class DatabaseInitializer(TestraDbContext db, ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);

        if (!await db.Workspaces.AnyAsync(cancellationToken))
        {
            db.Workspaces.Add(new Workspace { Name = "Local Workspace", IsDefault = true });
            logger.LogInformation("Seeded default workspace");
        }

        if (!await db.Settings.AnyAsync(cancellationToken))
        {
            db.Settings.Add(new AppSettings());
            logger.LogInformation("Seeded default settings");
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
