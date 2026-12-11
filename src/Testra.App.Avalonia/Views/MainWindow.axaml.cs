using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Abstractions.System;
using Testra.Application.DTOs;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class MainWindow : Window
{
    private string? _responseSplitPath;

    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) =>
        {
            // Wait for background storage initialization before issuing queries.
            await App.StorageReady;
            RestoreResponseSplit();

            if (ViewModel is { WorkspaceId: var id } && id == Guid.Empty)
            {
                await ViewModel.InitializeAsync();
            }
        };
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.P && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            e.Handled = true;
            await FindRequestAsync();
        }
    }

    private async void FindRequest_Click(object? sender, RoutedEventArgs e) => await FindRequestAsync();

    private async Task FindRequestAsync()
    {
        if (ViewModel is not { IsBusy: false } viewModel)
        {
            return;
        }

        var dialog = new RequestSearchWindow(viewModel.CollectionTree);
        if (await dialog.ShowDialog<Guid?>(this) is Guid id)
        {
            await viewModel.OpenRequestCommand.ExecuteAsync(id);
            viewModel.ShowRequestCommand.Execute(null);
        }
    }

    private void RestoreResponseSplit()
    {
        var paths = App.Services.GetRequiredService<IAppDataPathProvider>();
        _responseSplitPath = Path.Combine(paths.GetRootPath(), "response-split.txt");
        try
        {
            var stored = File.ReadAllText(_responseSplitPath);
            if (double.TryParse(stored, CultureInfo.InvariantCulture, out var ratio) && ratio is >= 0.1 and <= 0.9)
            {
                RequestResponseGrid.RowDefinitions[1].Height = new GridLength(ratio, GridUnitType.Star);
                RequestResponseGrid.RowDefinitions[3].Height = new GridLength(1 - ratio, GridUnitType.Star);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The layout defaults are usable when preferences are unavailable.
        }
    }

    private void ResponseSplit_DragCompleted(object? sender, VectorEventArgs e) => SaveResponseSplit();

    private void ResponseSplit_KeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down)
        {
            SaveResponseSplit();
        }
    }

    private void SaveResponseSplit()
    {
        var editor = RequestResponseGrid.RowDefinitions[1].ActualHeight;
        var response = RequestResponseGrid.RowDefinitions[3].ActualHeight;
        if (_responseSplitPath is null || editor <= 0 || response <= 0)
        {
            return;
        }

        var ratio = Math.Clamp(editor / (editor + response), 0.1, 0.9);
        try
        {
            File.WriteAllText(_responseSplitPath, ratio.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The current split remains usable if the preference cannot be written.
        }
    }

    private async void Environment_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is null) return;
        await ViewModel.SelectedEnvironmentChangedCommand.ExecuteAsync(null);
    }

    private void ToggleHistory_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        ViewModel.IsHistoryOpen = !ViewModel.IsHistoryOpen;
    }
    private async void ManageEnvironments_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var vm = App.Services.GetRequiredService<EnvironmentManagerViewModel>();
        await vm.LoadAsync(ViewModel.WorkspaceId);
        var dialog = new EnvironmentWindow { DataContext = vm };
        await dialog.ShowDialog(this);
        await ViewModel.RefreshEnvironmentsCommand.ExecuteAsync(null);
    }

    private async void Settings_Click(object? sender, RoutedEventArgs e)
    {
        var vm = App.Services.GetRequiredService<SettingsViewModel>();
        await vm.LoadAsync();
        var dialog = new SettingsWindow { DataContext = vm };
        await dialog.ShowDialog(this);
        if (ViewModel is { } viewModel)
        {
            await viewModel.RefreshModelDraftDisclosureAsync();
        }
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Postman Collection",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("JSON") { Patterns = ["*.json"] },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count == 0) return;
        await using var stream = await files[0].OpenReadAsync();
        using var reader = new StreamReader(stream);
        var json = await reader.ReadToEndAsync();
        await ViewModel.ImportCollectionCommand.ExecuteAsync(json);
    }

    private async void OpenScenario_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Scenario is not { IsBusy: false } scenario) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open scenario",
                FileTypeFilter = [new FilePickerFileType("Testra scenario") { Patterns = ["*.testra.json"] }]
            });
            if (files.Count == 0 || scenario.IsBusy) return;

            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var result = ScenarioFile.Read(await reader.ReadToEndAsync());
            if (scenario.IsBusy) return;
            if (result.Succeeded && result.Value is { } plan)
            {
                scenario.LoadPlan(plan);
            }
            else
            {
                scenario.Message = result.Error;
            }
        }
        catch (IOException)
        {
            scenario.Message = "The scenario file could not be opened.";
        }
        catch (UnauthorizedAccessException)
        {
            scenario.Message = "Access to the scenario file was denied.";
        }
    }

    private async void SaveScenario_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Scenario is not { IsBusy: false } scenario) return;
        var result = scenario.BuildPlan();
        if (!result.Succeeded || result.Value is not { } plan)
        {
            scenario.Message = result.Error;
            return;
        }

        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save scenario",
                SuggestedFileName = "scenario.testra.json",
                FileTypeChoices = [new FilePickerFileType("Testra scenario") { Patterns = ["*.testra.json"] }]
            });
            if (file is null) return;

            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await using (var writer = new StreamWriter(stream))
            {
                await writer.WriteAsync(ScenarioFile.Write(plan));
            }

            scenario.Message = "Scenario saved. Review the file for literal credentials before sharing.";
        }
        catch (IOException)
        {
            scenario.Message = "The scenario file could not be saved.";
        }
        catch (UnauthorizedAccessException)
        {
            scenario.Message = "Access to the scenario file was denied.";
        }
    }

    private async void NewRequest_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        await ViewModel.CreateRequestCommand.ExecuteAsync(ViewModel.SelectedNode);
    }

    private void Tab_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { Tag: RequestTabViewModel tab } && ViewModel is not null)
        {
            ViewModel.SelectedTab = tab;
        }
    }

    private void CloseTab_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RequestTabViewModel tab })
        {
            ViewModel?.CloseTabCommand.Execute(tab);
        }

        e.Handled = true;
    }

    /// <summary>
    /// Opens the request bound to a tree row. This runs on the row itself rather than through
    /// <c>SelectedItem</c> so clicking the row that is already selected still reopens it.
    /// </summary>
    private async void TreeRow_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is null || sender is not Border { Tag: TreeNodeViewModel node }) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (node.Kind != TreeNodeKind.Request) return;

        await ViewModel.OpenRequestCommand.ExecuteAsync(node.Id);
    }

    private async void TreeNewFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: TreeNodeViewModel node })
        {
            await ViewModel!.CreateFolderCommand.ExecuteAsync(node);
        }
    }

    private async void TreeNewRequest_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: TreeNodeViewModel node })
        {
            await ViewModel!.CreateRequestCommand.ExecuteAsync(node);
        }
    }

    private async void TreeExport_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null || sender is not MenuItem { Tag: TreeNodeViewModel node }) return;
        var collectionId = node.Kind == TreeNodeKind.Collection ? node.Id : node.CollectionId;
        if (collectionId is null) return;

        var json = await ViewModel.ExportCollectionJsonAsync(collectionId.Value);
        if (json is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export collection",
            SuggestedFileName = $"{node.Name}.postman_collection.json",
            FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });

        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(json);
    }

    private async void TreeDelete_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: TreeNodeViewModel node })
        {
            await ViewModel!.DeleteNodeCommand.ExecuteAsync(node);
        }
    }

    // The item template keeps a press handler on the card so re-clicking an already-selected
    // row still reopens it; SelectionChanged alone stays silent in that case.
    private async void HistoryRow_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is null || sender is not Border { Tag: HistoryItemDto item }) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        await ViewModel.ReopenHistoryCommand.ExecuteAsync(item);
    }

    /// <summary>
    /// A single click in the history drawer loads that entry straight into the request panel.
    /// Waiting for a double click made the panel look unresponsive, since selecting a row was
    /// otherwise a no-op.
    /// </summary>
    private async void History_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: HistoryItemDto item })
        {
            await ViewModel!.ReopenHistoryCommand.ExecuteAsync(item);
        }
    }

    private async void CopyResponse_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedTab is null ||
            (string.IsNullOrEmpty(ViewModel.SelectedTab.ResponseBody) &&
             string.IsNullOrEmpty(ViewModel.SelectedTab.ResponseBodyFull)))
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var body = string.IsNullOrEmpty(ViewModel.SelectedTab.ResponseBodyFull)
            ? ViewModel.SelectedTab.ResponseBody
            : ViewModel.SelectedTab.ResponseBodyFull;

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(body));
        await clipboard.SetDataAsync(data);
        ViewModel.StatusMessage = "Response copied to clipboard";
    }
}
