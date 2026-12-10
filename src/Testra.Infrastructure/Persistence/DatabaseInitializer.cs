using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence;

public sealed class DatabaseInitializer(TestraDbContext db, ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await EnsureLlmColumnsAsync(cancellationToken);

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

    /// <summary>
    /// EnsureCreated does not add columns to a database that already exists.
    /// These three columns arrived with the scenario runner.
    /// </summary>
    internal async Task EnsureLlmColumnsAsync(CancellationToken cancellationToken = default)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using (var exists = connection.CreateCommand())
        {
            exists.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'Settings' LIMIT 1;";
            var found = await exists.ExecuteScalarAsync(cancellationToken);
            if (found is null or DBNull)
            {
                return;
            }
        }

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info('Settings');";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                existing.Add(reader.GetString(1));
            }
        }

        if (!existing.Contains("LlmBaseUrl"))
        {
            logger.LogInformation("Adding Settings.LlmBaseUrl");
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"Settings\" ADD COLUMN \"LlmBaseUrl\" TEXT NOT NULL DEFAULT ''",
                cancellationToken);
        }

        if (!existing.Contains("LlmModel"))
        {
            logger.LogInformation("Adding Settings.LlmModel");
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"Settings\" ADD COLUMN \"LlmModel\" TEXT NOT NULL DEFAULT ''",
                cancellationToken);
        }

        if (!existing.Contains("LlmApiKeyProtected"))
        {
            logger.LogInformation("Adding Settings.LlmApiKeyProtected");
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"Settings\" ADD COLUMN \"LlmApiKeyProtected\" TEXT NOT NULL DEFAULT ''",
                cancellationToken);
        }
    }
}
