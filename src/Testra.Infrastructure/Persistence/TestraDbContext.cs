using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Testra.Domain.Entities;
using Testra.Domain.ValueObjects;
using EnvironmentEntity = Testra.Domain.Entities.Environment;

namespace Testra.Infrastructure.Persistence;

public sealed class TestraDbContext(DbContextOptions<TestraDbContext> options) : DbContext(options)
{
    private static readonly JsonSerializerOptions JsonOptions = new();

    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<ApiRequest> Requests => Set<ApiRequest>();
    public DbSet<EnvironmentEntity> Environments => Set<EnvironmentEntity>();
    public DbSet<Variable> Variables => Set<Variable>();
    public DbSet<HistoryEntry> History => Set<HistoryEntry>();
    public DbSet<AppSettings> Settings => Set<AppSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Workspace>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<Collection>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.WorkspaceId);
            e.Ignore(x => x.Folders);
            e.Ignore(x => x.Requests);
            e.Ignore(x => x.Variables);
        });

        modelBuilder.Entity<Folder>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.CollectionId);
            e.Ignore(x => x.Children);
            e.Ignore(x => x.Requests);
        });

        modelBuilder.Entity<ApiRequest>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Url).HasMaxLength(4000);
            e.HasIndex(x => x.CollectionId);
            e.Property(x => x.QueryParams).HasConversion(CreateListConverter<KeyValuePairItem>(), CreateListComparer<KeyValuePairItem>());
            e.Property(x => x.Headers).HasConversion(CreateListConverter<KeyValuePairItem>(), CreateListComparer<KeyValuePairItem>());
            e.Property(x => x.Body).HasConversion(CreateConverter<RequestBody>(), CreateComparer<RequestBody>());
            e.Property(x => x.Auth).HasConversion(CreateConverter<RequestAuth>(), CreateComparer<RequestAuth>());
        });

        modelBuilder.Entity<EnvironmentEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.WorkspaceId);
            e.Ignore(x => x.Variables);
        });

        modelBuilder.Entity<Variable>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Key).HasMaxLength(200).IsRequired();
            e.Property(x => x.Value).HasMaxLength(8000);
            e.HasIndex(x => x.EnvironmentId);
            e.HasIndex(x => x.CollectionId);
            e.HasIndex(x => x.WorkspaceId);
        });

        modelBuilder.Entity<HistoryEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Url).HasMaxLength(4000);
            e.Property(x => x.RequestSnapshotJson).HasColumnType("TEXT");
            e.HasIndex(x => new { x.WorkspaceId, x.ExecutedAt });
        });

        modelBuilder.Entity<AppSettings>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Theme).HasMaxLength(50);
            e.Property(x => x.LlmBaseUrl).HasMaxLength(2000);
            e.Property(x => x.LlmModel).HasMaxLength(200);
            e.Property(x => x.LlmApiKeyProtected).HasColumnType("TEXT");
        });
    }

    private static ValueConverter<T, string> CreateConverter<T>() where T : class, new() =>
        new(
            v => JsonSerializer.Serialize(v, JsonOptions),
            v => string.IsNullOrWhiteSpace(v)
                ? new T()
                : JsonSerializer.Deserialize<T>(v, JsonOptions) ?? new T());

    private static ValueComparer<T> CreateComparer<T>() where T : class, new() =>
        new(
            (l, r) => JsonSerializer.Serialize(l, JsonOptions) == JsonSerializer.Serialize(r, JsonOptions),
            v => JsonSerializer.Serialize(v, JsonOptions).GetHashCode(),
            v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, JsonOptions), JsonOptions) ?? new T());

    private static ValueConverter<List<T>, string> CreateListConverter<T>() =>
        new(
            v => JsonSerializer.Serialize(v ?? new List<T>(), JsonOptions),
            v => string.IsNullOrWhiteSpace(v)
                ? new List<T>()
                : JsonSerializer.Deserialize<List<T>>(v, JsonOptions) ?? new List<T>());

    private static ValueComparer<List<T>> CreateListComparer<T>() =>
        new(
            (l, r) => JsonSerializer.Serialize(l ?? new List<T>(), JsonOptions) == JsonSerializer.Serialize(r ?? new List<T>(), JsonOptions),
            v => JsonSerializer.Serialize(v ?? new List<T>(), JsonOptions).GetHashCode(),
            v => JsonSerializer.Deserialize<List<T>>(JsonSerializer.Serialize(v ?? new List<T>(), JsonOptions), JsonOptions) ?? new List<T>());
}
