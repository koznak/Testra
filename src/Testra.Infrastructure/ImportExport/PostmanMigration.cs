using System.Text.Json;
using Testra.Application.Features.Scenarios;
using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Security;
using Testra.Application.Features.Collections;
using Testra.Infrastructure.Persistence;
using Env = Testra.Domain.Entities.Environment;

namespace Testra.Infrastructure.ImportExport;

// One isolated service scope per preview. Nothing is persisted until the user confirms.
public sealed class PostmanMigration(TestraDbContext db, ICollectionImporter importer, ISecretProtector secrets)
    : IPostmanMigration
{
    private bool ready;

    public async Task<string> PreviewAsync(Guid workspace, IEnumerable<string> documents, CancellationToken token = default)
    {
        ready = false;
        db.ChangeTracker.Clear();
        var report = new List<string>();
        var globals = (await db.Variables.Where(v => v.WorkspaceId == workspace)
            .Select(v => v.Key).ToListAsync(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = (await db.Collections.Where(c => c.WorkspaceId == workspace).Select(c => c.Name)
            .ToListAsync(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var environments = (await db.Environments.Where(e => e.WorkspaceId == workspace).Select(e => e.Name)
            .ToListAsync(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var json in documents)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("item", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                var collection = await importer.ImportPostmanV21Async(json, workspace, token);
                collection.Name = Unique(names, collection.Name);
                report.Add($"{collection.Name} · {collection.Folders.Count} folders, {collection.Requests.Count} requests, {collection.Variables.Count} variables");
                foreach (var request in collection.Requests)
                {
                    request.Auth = RequestCredentialStorage.Protect(request.Auth, secrets);
                    if (PostmanTests.Read(request.Body, secrets) is { } tests)
                        report.Add($"  {request.Name} · {tests.Summary}");
                }
                db.Collections.Add(collection);
                db.Folders.AddRange(collection.Folders);
                db.Requests.AddRange(collection.Requests);
                db.Variables.AddRange(collection.Variables);
                continue;
            }

            var scope = root.GetProperty("_postman_variable_scope").GetString();
            var variables = PostmanCollectionImporter.ReadVariables(root.GetProperty("values"));
            if (scope == "environment")
            {
                var env = new Env { WorkspaceId = workspace, Name = Unique(environments, root.GetProperty("name").GetString() ?? "Imported") };
                foreach (var variable in variables) variable.EnvironmentId = env.Id;
                db.Environments.Add(env);
                report.Add($"Environment {env.Name} · {variables.Count} variables");
            }
            else if (scope == "globals")
            {
                var skipped = variables.RemoveAll(v => !globals.Add(v.Key));
                foreach (var variable in variables) variable.WorkspaceId = workspace;
                report.Add($"Globals · {variables.Count} added, {skipped} existing keys skipped");
            }
            else throw new InvalidDataException("Unknown Postman file.");
            db.Variables.AddRange(variables);
        }

        foreach (var variable in db.Variables.Local.Where(v => v.IsSecret))
            variable.Value = secrets.Protect(variable.Value);
        ready = report.Count > 0;
        return string.Join("\n", report);
    }

    private static string Unique(HashSet<string> names, string name)
    {
        var candidate = name;
        for (var n = 2; !names.Add(candidate); n++) candidate = $"{name} ({n})";
        return candidate;
    }

    public async Task CommitAsync(CancellationToken token = default)
    {
        if (!ready) throw new InvalidOperationException("Preview files first.");
        ready = false;
        await db.SaveChangesAsync(token);
    }
}
