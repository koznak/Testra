using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Testra.Application.Abstractions.Security;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Infrastructure;
using Testra.Infrastructure.Persistence;

if (args.Length != 1 || Directory.Exists(args[0]) || File.Exists(args[0]))
{
    Console.Error.WriteLine("Pass a new directory for the synthetic performance fixture.");
    return 2;
}

var directory = Path.GetFullPath(args[0]);
System.Environment.SetEnvironmentVariable("TESTRA_DATA_HOME", directory);
var services = new ServiceCollection();
services.AddLogging();
services.AddInfrastructure();
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
var db = scope.ServiceProvider.GetRequiredService<TestraDbContext>();
var workspace = db.Workspaces.Single();
db.Settings.Single().StartupView = "Request";

var collection = new Collection { WorkspaceId = workspace.Id, Name = "Performance fixture" };
var folders = Enumerable.Range(1, 20).Select(index => new Folder
{
    CollectionId = collection.Id, Name = $"Folder {index:00}", SortOrder = index
}).ToArray();
var requests = Enumerable.Range(1, 2000).Select(index => new ApiRequest
{
    CollectionId = collection.Id, FolderId = folders[(index - 1) / 100].Id,
    Name = $"Request {index:0000}", Url = $"https://example.test/{index}", Method = HttpMethodType.Get,
    SortOrder = index
}).ToArray();
db.Collections.Add(collection);
db.Folders.AddRange(folders);
db.Requests.AddRange(requests);
db.History.AddRange(requests.Take(1000).Select(request => new HistoryEntry
{
    WorkspaceId = workspace.Id, RequestId = request.Id, RequestName = request.Name, Url = request.Url,
    Method = request.Method, StatusCode = 200
}));
await db.SaveChangesAsync();

var session = JsonSerializer.Serialize(new
{
    WorkspaceId = workspace.Id, SelectedTab = 0,
    Tabs = requests.Take(20).Select(request => new { RequestId = request.Id, IsDirty = false, EditorTab = 0 }),
    ScenarioDescription = "", ScenarioSteps = Array.Empty<object>()
});
var protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();
await File.WriteAllTextAsync(Path.Combine(directory, "workbench-v1.session"), protector.Protect(session));
Console.WriteLine(directory);
return 0;
