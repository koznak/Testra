using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Infrastructure.Persistence;
using Testra.Infrastructure.Persistence.Repositories;

namespace Testra.Infrastructure.Tests;

public class CollectionRepositoryTests
{
    [Fact]
    public async Task AddAndGetWithTree_PersistsRequests()
    {
        await using var db = CreateDb();
        var repo = new CollectionRepository(db);
        var workspaceId = Guid.NewGuid();
        var collection = new Collection { WorkspaceId = workspaceId, Name = "API" };

        await repo.AddAsync(collection);
        await repo.AddRequestAsync(new ApiRequest
        {
            CollectionId = collection.Id,
            Name = "Health",
            Method = HttpMethodType.Get,
            Url = "https://example.com/health"
        });

        var tree = await repo.GetWithTreeAsync(collection.Id);
        tree.Should().NotBeNull();
        tree!.Requests.Should().ContainSingle(r => r.Name == "Health");
    }

    private static TestraDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<TestraDbContext>()
            .UseSqlite($"Data Source={Path.Combine(Path.GetTempPath(), $"testra-test-{Guid.NewGuid():N}.db")}")
            .Options;
        var db = new TestraDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }
}
