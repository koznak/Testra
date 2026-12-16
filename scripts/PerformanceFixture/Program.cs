using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Testra.Application.Abstractions.Security;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Infrastructure;
using Testra.Infrastructure.Persistence;

if (args is ["--verify-restore", var fixture])
{
    System.Environment.SetEnvironmentVariable("TESTRA_DATA_HOME", Path.GetFullPath(fixture));
    var validationServices = new ServiceCollection();
    validationServices.AddLogging();
    Testra.Application.DependencyInjection.AddApplication(validationServices);
    validationServices.AddInfrastructure();
    validationServices.AddSingleton<Testra.App.Avalonia.Services.WorkbenchSessionStore>();
    validationServices.AddSingleton<Testra.App.Avalonia.Services.ScenarioBaselines>();
    await using var validationProvider = validationServices.BuildServiceProvider();
    var vm = new Testra.App.Avalonia.ViewModels.MainViewModel(
        validationProvider.GetRequiredService<Testra.Application.Abstractions.Messaging.IMediator>(),
        new ImmediateDispatcher(),
        validationProvider.GetRequiredService<Testra.App.Avalonia.Services.WorkbenchSessionStore>(),
        validationProvider.GetRequiredService<Testra.App.Avalonia.Services.ScenarioBaselines>());
    await vm.InitializeAsync();
    if (vm.OpenTabs.Count != 20 || vm.SelectedTab is not { IsDeferred: false } ||
        vm.OpenTabs.Count(tab => tab.IsDeferred) != 19 || vm.HistoryItems.Count != 0)
    {
        throw new InvalidOperationException("Expected one active tab, nineteen deferred tabs and an unloaded history pane.");
    }

    var next = vm.OpenTabs[1];
    vm.SelectedTab = next;
    vm.IsHistoryOpen = true;
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    while (next.IsDeferred || vm.HistoryItems.Count == 0)
    {
        await Task.Delay(10, timeout.Token);
    }

    if (next.Url != "https://example.test/2" || next.IsDirty || vm.OpenTabs.Count != 20)
    {
        throw new InvalidOperationException("Deferred tab did not restore its saved request.");
    }

    var body = "[" + string.Join(",", Enumerable.Repeat("""{"id":1,"ok":true}""", 4000)) + "]";
    next.SelectedResponseTab = 1;
    next.ResponseBodyFull = body;
    if (next.RawResponsePreview.Length != Testra.Application.Common.ResponseBodyFormatter.DefaultPreviewLimit ||
        next.ResponseBody.Length != 0)
    {
        throw new InvalidOperationException("Raw view should use a bounded preview without formatting Pretty.");
    }

    vm.SelectedTab = vm.OpenTabs[0];
    if (next.RawResponsePreview.Length != 0 || next.ResponseBodyFull != body)
    {
        throw new InvalidOperationException("Inactive tabs should release previews and keep their full response.");
    }

    vm.SelectedTab = next;
    next.SelectedResponseTab = 0;
    while (next.ResponseBody.Length == 0)
    {
        await Task.Delay(10, timeout.Token);
    }

    if (!next.ResponseBody.Contains("\"id\": 1", StringComparison.Ordinal) || !next.IsResponseBodyPartial)
    {
        throw new InvalidOperationException("Pretty should rebuild the indented preview on demand.");
    }

    var folder = vm.CollectionTree.Single().Children[0];
    var visibleCount = vm.VisibleCollectionNodes.Count;
    vm.SetCollectionExpanded(folder, false);
    if (vm.VisibleCollectionNodes.Count != visibleCount - folder.Children.Count || vm.SelectedNode != folder)
    {
        throw new InvalidOperationException("Collapsing a folder did not remove its visible descendants.");
    }
    vm.SetCollectionExpanded(folder, true);
    if (vm.VisibleCollectionNodes.Count != visibleCount)
    {
        throw new InvalidOperationException("Expanding a folder did not restore its descendants.");
    }

    var firstId = vm.HistoryItems[0].Id;
    await vm.OlderHistoryCommand.ExecuteAsync(null);
    if (!vm.HasNewerHistory || vm.HistoryItems.Count != 100 || vm.HistoryItems.Any(item => item.Id == firstId))
    {
        throw new InvalidOperationException("History did not advance by one bounded page.");
    }
    await vm.ReopenHistoryCommand.ExecuteAsync(vm.HistoryItems[0]);
    if (vm.SelectedTab?.HistoryId != vm.HistoryItems[0].Id)
    {
        throw new InvalidOperationException("A paged history row did not reopen from its full detail.");
    }

    Console.WriteLine("Active tab restored, inactive tab loaded on selection, and history loaded on opening.");
    Console.WriteLine("Collection expansion and paged history replay passed.");
    Console.WriteLine("Response views build on demand and keep full bodies when inactive.");
    return 0;
}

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


file sealed class ImmediateDispatcher : Testra.App.Avalonia.Services.IUiDispatcher
{
    public Task RunAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
