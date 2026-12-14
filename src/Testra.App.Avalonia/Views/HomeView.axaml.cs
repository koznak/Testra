using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.DTOs;
using Testra.Application.Features.History;
using Testra.Application.Features.Requests;
using Testra.Domain.Enums;

namespace Testra.App.Avalonia.Views;

public partial class HomeView : UserControl
{
    public HomeView() => InitializeComponent();
    private MainWindow? Shell => TopLevel.GetTopLevel(this) as MainWindow;

    public async Task RefreshAsync(MainViewModel vm)
    {
        var workspace = vm.WorkspaceId;
        if (workspace == Guid.Empty) return;
        var recent = await App.Services.GetRequiredService<IMediator>().SendAsync(new GetHistoryQuery(workspace, 5, 0));
        if (workspace != vm.WorkspaceId) return;
        Recents.ItemsSource = recent.Value;
        Empty.IsVisible = recent.Value is not { Count: > 0 };
    }

    private void Action_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string action }) Shell?.Navigate(action);
    }

    private async void Recent_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is Button { Tag: HistoryItemDto entry })
            await vm.ReopenHistoryCommand.ExecuteAsync(entry);
    }

    private void Goal_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers is KeyModifiers.Meta or KeyModifiers.Control)
        {
            e.Handled = true;
            Continue_Click(sender, e);
        }
    }

    private async void Continue_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || Shell is not { } shell) return;
        var text = Goal.Text?.Trim() ?? "";
        if (text.Length == 0) { Goal.Focus(); return; }
        if (text.StartsWith("curl ", StringComparison.Ordinal) || text.StartsWith("curl\t", StringComparison.Ordinal))
        {
            try
            {
                var curl = CurlImport.Parse(text);
                shell.Navigate("New request");
                var tab = vm.SelectedTab!;
                tab.Method = curl.Method;
                tab.Url = curl.Url;
                foreach (var header in curl.Headers) tab.Headers.Insert(tab.Headers.Count - 1, KeyValueRowViewModel.FromModel(header));
                if (curl.Body != null)
                {
                    var type = curl.Headers.FirstOrDefault(h => h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))?.Value;
                    tab.BodyContentType = type ?? "application/x-www-form-urlencoded";
                    tab.BodyMode = type?.Contains("json", StringComparison.OrdinalIgnoreCase) == true ? BodyMode.Json : BodyMode.Raw;
                    tab.BodyContent = curl.Body;
                }
                vm.StatusMessage = "Imported cURL locally. Review before sending.";
            }
            catch (FormatException error) { vm.StatusMessage = error.Message; return; }
        }
        else
        {
            if (vm.Scenario.IsBusy) { vm.StatusMessage = "Wait for the active scenario to finish."; return; }
            if (vm.Scenario.Description.Length > 0 && vm.Scenario.Description != text &&
                !await shell.ConfirmDescriptionAsync()) return;
            vm.Scenario.Description = text;
            shell.Navigate("Scenarios");
            vm.StatusMessage = "Review the goal and select Draft when ready.";
        }
        Goal.Clear();
    }
}
