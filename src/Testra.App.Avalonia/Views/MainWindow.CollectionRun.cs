using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Entities;

namespace Testra.App.Avalonia.Views;

public partial class MainWindow
{
    private async void RunRequests_Click(object? sender, RoutedEventArgs e) => await RunCollectionAsync(sender, false);
    private async void RunData_Click(object? sender, RoutedEventArgs e) => await RunCollectionAsync(sender, true);

    private async Task RunCollectionAsync(object? sender, bool withData)
    {
        if (ViewModel is not { } vm || sender is not MenuItem { Tag: TreeNodeViewModel node }) return;
        try
        {
            using var scope = App.Services.CreateScope();
            var services = scope.ServiceProvider;
            var collection = await services.GetRequiredService<ICollectionRepository>()
                .GetWithTreeAsync(node.IsCollection ? node.Id : node.CollectionId!.Value);
            if (collection is null || collection.WorkspaceId != vm.WorkspaceId) return;
            var run = CollectionRun.Create(collection, services.GetRequiredService<ISecretProtector>(), node.IsFolder ? node.Id : null);
            List<Variable[]> rows = [[]];
            if (withData)
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose iteration data", FileTypeFilter = [new FilePickerFileType("Data") { Patterns = ["*.json", "*.csv"] }]
                });
                if (files.Count == 0) return;
                using var reader = new StreamReader(await files[0].OpenReadAsync());
                rows = IterationData.Read(await reader.ReadToEndAsync(), files[0].Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase));
            }
            var environment = vm.SelectedEnvironment;
            var preview = $"{run.Requests.Count} saved requests × {rows.Count} iterations\nEnvironment: {environment?.Name ?? "None"}\n" +
                "Requests without status tests or contracts expect 2xx. Changes to remote data can be permanent.\n\n" +
                string.Join("\n", run.Requests.Select(r => $"{r.Method.ToString().ToUpperInvariant()}  {r.Name}"));
            if (!await ReviewAsync($"Run {node.Name}", preview, "Send requests")) return;

            using var stop = new CancellationTokenSource();
            var label = new TextBlock();
            var cancel = new Button { Content = "Stop" };
            var progress = new Window { Title = "Running requests", Width = 440, Height = 160,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel { Margin = new global::Avalonia.Thickness(20), Spacing = 12, Children = { label, cancel } } };
            cancel.Click += (_, _) => stop.Cancel();
            progress.Closing += (_, _) => stop.Cancel();
            var reports = new List<XElement>();
            var lines = new List<string>();
            var closed = progress.ShowDialog(this);
            try
            {
                for (var index = 0; index < rows.Count; index++)
                {
                    var name = $"Iteration {index + 1}";
                    var updates = new Progress<ScenarioStepUpdate>(update =>
                        label.Text = $"{name} of {rows.Count} · Request {update.Index + 1} of {update.Count}");
                    var result = await services.GetRequiredService<IMediator>().SendAsync(new RunScenarioCommand(
                        vm.WorkspaceId, environment?.Id, run.Plan, updates, rows[index],
                        (origin, token) => Dispatcher.UIThread.InvokeAsync(async () => !token.IsCancellationRequested &&
                            await ReviewAsync("Confirm destination", $"Send to {origin.Origin}?", "Send", progress)),
                        InteractiveOAuth: true, Collection: run), stop.Token);
                    if (result.Value is not { } outcome) throw new InvalidDataException(result.Error ?? "Run failed.");
                    reports.Add(JUnitReport.CreateReport(name, run.Plan, outcome));
                    lines.Add($"{name} · {outcome.Summary}");
                    foreach (var step in outcome.Steps)
                    {
                        lines.Add($"  {(step.Passed ? "PASS" : "FAIL")}  {step.Name} · {step.StatusCode} · {step.DurationMs} ms");
                        lines.AddRange(step.Assertions.Where(a => !a.Passed).Select(a => $"    {a.Text}"));
                    }
                }
            }
            finally
            {
                if (progress.IsVisible) progress.Close();
                await closed;
            }
            await vm.RefreshHistoryCommand.ExecuteAsync(null);
            if (!await ReviewAsync("Collection results", string.Join("\n", lines), "Save JUnit")) return;
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "testra-results.xml" });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            new XDocument(JUnitReport.Combine(reports)).Save(stream);
        }
        catch (OperationCanceledException) { vm.StatusMessage = "Collection run cancelled."; }
        catch (InvalidDataException ex) { vm.StatusMessage = ex.Message; }
        catch (Exception) { vm.StatusMessage = "Could not complete the collection run. Check data files and local credentials."; }
    }
}
