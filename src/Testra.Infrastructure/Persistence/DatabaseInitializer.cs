using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence;

public sealed class DatabaseInitializer(TestraDbContext db, ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await UpgradeSchemaAsync(cancellationToken);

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

    internal async Task UpgradeSchemaAsync(CancellationToken cancellationToken = default)
    {
        // Version 0 covers the unversioned desktop databases and a fresh EF-created schema.
        // SQLite takes the write lock before checking the version, so simultaneous starts
        // cannot attempt the same upgrade twice.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var connection = db.Database.GetDbConnection();
        await using var version = connection.CreateCommand();
        version.Transaction = transaction.GetDbTransaction();
        version.CommandText = "PRAGMA user_version;";
        var current = Convert.ToInt64(await version.ExecuteScalarAsync(cancellationToken));

        switch (current)
        {
            case 0:
                await UpgradeUnversionedSchemaAsync(transaction, cancellationToken);
                goto case 1;
            case 1:
                var columns = await GetSettingsColumnsAsync(transaction, cancellationToken);
                if (!columns.Contains("StartupView"))
                {
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "Settings" ADD COLUMN "StartupView" TEXT NOT NULL DEFAULT 'Scenario'""",
                        cancellationToken);
                }

                goto case 2;
            case 2:
                var modelColumns = await GetSettingsColumnsAsync(transaction, cancellationToken);
                if (!modelColumns.Contains("LlmStreaming"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "Settings" ADD COLUMN "LlmStreaming" INTEGER NOT NULL DEFAULT 0""", cancellationToken);
                if (!modelColumns.Contains("LlmTimeoutSeconds"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "Settings" ADD COLUMN "LlmTimeoutSeconds" INTEGER NOT NULL DEFAULT 90""", cancellationToken);
                await db.Database.ExecuteSqlRawAsync("PRAGMA user_version = 3;", cancellationToken);
                break;
            case 3:
                break;
            default:
                throw new InvalidOperationException($"Database schema version {current} is unsupported by this build.");
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task UpgradeUnversionedSchemaAsync(
        IDbContextTransaction transaction, CancellationToken cancellationToken)
    {
        var existing = await GetSettingsColumnsAsync(transaction, cancellationToken);

        if (!existing.Contains("LlmBaseUrl"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Settings" ADD COLUMN "LlmBaseUrl" TEXT NOT NULL DEFAULT ''""",
                cancellationToken);
        }

        if (!existing.Contains("LlmModel"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Settings" ADD COLUMN "LlmModel" TEXT NOT NULL DEFAULT ''""",
                cancellationToken);
        }

        if (!existing.Contains("LlmApiKeyProtected"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Settings" ADD COLUMN "LlmApiKeyProtected" TEXT NOT NULL DEFAULT ''""",
                cancellationToken);
        }

        logger.LogInformation("Upgraded Testra storage to schema version 1");
    }

    private async Task<HashSet<string>> GetSettingsColumnsAsync(
        IDbContextTransaction transaction, CancellationToken cancellationToken)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = "PRAGMA table_info('Settings');";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                existing.Add(reader.GetString(1));
            }
        }

        if (existing.Count == 0)
        {
            throw new InvalidOperationException("Cannot upgrade a Testra database without its Settings table.");
        }

        return existing;
    }
}
