using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Testra.Infrastructure.Persistence;

namespace Testra.Infrastructure.Tests;

public class LlmSettingsSchemaTests
{
    [Fact]
    public async Task Upgrade_preserves_v2_model_and_uses_legacy_defaults()
    {
        await using var db = new TestraDbContext(new DbContextOptionsBuilder<TestraDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE Settings (LlmModel TEXT NOT NULL);
            INSERT INTO Settings VALUES ('local');
            PRAGMA user_version = 2;
            """);
        var initializer = new DatabaseInitializer(db, NullLogger<DatabaseInitializer>.Instance);
        await initializer.UpgradeSchemaAsync();
        await initializer.UpgradeSchemaAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT LlmModel, LlmStreaming, LlmTimeoutSeconds FROM Settings";
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        Assert.Equal("local", row.GetString(0));
        Assert.False(row.GetBoolean(1));
        Assert.Equal(90, row.GetInt32(2));
    }

    [Fact]
    public async Task UpgradeSchemaAsync_BaselinesExistingSettingsAndCanRunTwice()
    {
        var path = Path.Combine(Path.GetTempPath(), $"testra-schema-{Guid.NewGuid():N}.db");
        try
        {
            await using (var setup = new SqliteConnection($"Data Source={path}"))
            {
                await setup.OpenAsync();
                await using var create = setup.CreateCommand();
                create.CommandText =
                    """
                    CREATE TABLE Settings (
                        Id TEXT NOT NULL CONSTRAINT PK_AppSettings PRIMARY KEY,
                        Theme TEXT NOT NULL,
                        RequestTimeoutSeconds INTEGER NOT NULL,
                        ValidateSsl INTEGER NOT NULL,
                        MaxResponseBodyBytes INTEGER NOT NULL,
                        FollowRedirects INTEGER NOT NULL,
                        DefaultHeadersJson TEXT NOT NULL
                    );
                    """;
                await create.ExecuteNonQueryAsync();
            }

            var options = new DbContextOptionsBuilder<TestraDbContext>().UseSqlite($"Data Source={path}").Options;
            await using var db = new TestraDbContext(options);
            var initializer = new DatabaseInitializer(db, NullLogger<DatabaseInitializer>.Instance);

            await initializer.UpgradeSchemaAsync();
            await initializer.UpgradeSchemaAsync();

            var connection = db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using var version = connection.CreateCommand();
            version.CommandText = "PRAGMA user_version;";
            (await version.ExecuteScalarAsync()).Should().Be(3L);

            var columns = new List<string>();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info('Settings');";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                columns.Add(reader.GetString(1));
            }

            columns.Should().Contain(["LlmBaseUrl", "LlmModel", "LlmApiKeyProtected", "StartupView", "LlmStreaming", "LlmTimeoutSeconds"]);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
