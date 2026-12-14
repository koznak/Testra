using System.Globalization;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Features.Scenarios;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Testra.Application.Abstractions.ImportExport;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Abstractions.System;
using Testra.Application.DTOs;

namespace Testra.App.Avalonia.Views;

public partial class MainWindow : Window
{
    private string? _responseSplitPath;

    public MainWindow()
    {
        InitializeComponent();
        InitializeShell();
        Closing += (_, _) => ViewModel?.SaveSession();
        Opened += async (_, _) =>
        {
            Testra.App.Avalonia.Services.StartupTrace.Mark("window-opened");
            // Wait for background storage initialization before issuing queries.
            await App.StorageReady;


            if (ViewModel is { WorkspaceId: var id } && id == Guid.Empty)
            {
                await ViewModel.InitializeAsync(App.InitialWorkspace);
                if (ViewModel.StatusMessage == "Ready")
                {
                    await Dispatcher.UIThread.InvokeAsync(
                        () => Testra.App.Avalonia.Services.StartupTrace.Mark("workspace-ready"),
                        DispatcherPriority.Background);
                }
            }
        };
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta && e.Key is Key.K or Key.N)
        {
            e.Handled = true;
            if (e.Key == Key.K) Palette_Click(this, new RoutedEventArgs());
            else Navigate("New request");
            return;
        }
        if (!e.Handled && e.Key == Key.Enter && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            e.Handled = true;
            if (_copilotPanel?.IsKeyboardFocusWithin == true) await _copilotPanel.AskAsync();
            else if (ViewModel is { IsRequestMode: true } vm) await vm.SendSelectedTabCommand.ExecuteAsync(null);
            return;
        }
        if (e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta &&
            ViewModel is { IsRequestMode: true, SelectedTab.HasResponse: true })
        {
            e.Handled = true;
            ShowResponseFind();
            return;
        }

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

    private Grid RequestResponseGrid = null!;
    private Grid ResponseFindBar = null!;
    private TextBox ResponseFindText = null!;
    private TextBox RawResponseText = null!;
    private TextBox UrlEditor = null!;

    private void ClientReady(object? sender, global::Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        RequestResponseGrid = e.NameScope.Get<Grid>("RequestResponseGrid");
        ResponseFindBar = e.NameScope.Get<Grid>("ResponseFindBar");
        ResponseFindText = e.NameScope.Get<TextBox>("ResponseFindText");
        RawResponseText = e.NameScope.Get<TextBox>("RawResponseText");
        UrlEditor = e.NameScope.Get<TextBox>("UrlEditor");
        RestoreResponseSplit();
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

    private async void ImportOpenApi_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var selected = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "OpenAPI document",
            FileTypeFilter = [new FilePickerFileType("OpenAPI") { Patterns = ["*.json", "*.yaml", "*.yml"] }]
        });
        if (selected.Count == 0) return;

        try
        {
            await using var stream = await selected[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var buffer = new char[5_000_001];
            var count = await reader.ReadBlockAsync(buffer);
            var document = App.Services.GetRequiredService<IOpenApiImporter>().Read(new string(buffer, 0, count));
            var operations = new StackPanel { Spacing = 5 };
            var checks = document.Operations.Select(operation => new CheckBox
            {
                Content = $"{operation.Tag} · {operation.Request.Method.ToString().ToUpperInvariant()} · {operation.Request.Name}",
                Tag = operation.Request.Id,
                IsChecked = true
            }).ToArray();
            foreach (var check in checks) operations.Children.Add(check);
            var profile = new TextBox { PlaceholderText = "Existing OAuth profile (optional)" };
            var import = new Button { Content = "Import selected operations", IsEnabled = checks.Length > 0 };
            var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 8,
                Margin = new global::Avalonia.Thickness(16) };
            layout.Children.Add(new TextBlock { Text = document.Title });
            var scroll = new ScrollViewer { Content = operations };
            Grid.SetRow(scroll, 1);
            Grid.SetRow(profile, 2);
            Grid.SetRow(import, 3);
            layout.Children.Add(scroll);
            layout.Children.Add(profile);
            layout.Children.Add(import);
            var dialog = new Window { Title = "Review OpenAPI import", Width = 660, Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = layout };
            import.Click += (_, _) => dialog.Close(true);
            if (await dialog.ShowDialog<bool>(this))
            {
                await vm.ImportOpenApiAsync(document,
                    checks.Where(check => check.IsChecked == true).Select(check => (Guid)check.Tag!).ToHashSet(),
                    string.IsNullOrWhiteSpace(profile.Text) ? null : profile.Text.Trim());
            }
        }
        catch (Exception ex) when (ex is FormatException or IOException or InvalidOperationException or ArgumentException)
        {
            vm.StatusMessage = $"OpenAPI import failed: {ex.Message}";
        }
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Postman collections, environments and globals",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("JSON") { Patterns = ["*.json"] },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count == 0) return;
        try
        {
            using var scope = App.Services.CreateScope();
            var migration = scope.ServiceProvider.GetRequiredService<IPostmanMigration>();
            var documents = new List<string>();
            foreach (var file in files)
            {
                await using var stream = await file.OpenReadAsync();
                using var reader = new StreamReader(stream);
                documents.Add(await reader.ReadToEndAsync());
            }
            var workspace = ViewModel.WorkspaceId;
            var report = await Task.Run(() => migration.PreviewAsync(workspace, documents));
            if (!await ReviewAsync("Review Postman import", report +
                "\n\nGlobals affect the entire workspace. Review literal headers and bodies for sensitive data. No requests will be sent.", "Import")) return;
            await migration.CommitAsync();
            await ViewModel.RefreshImportedAsync();
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = ex is InvalidDataException ? ex.Message : "Import failed. Check the Postman JSON files and local storage.";
        }
    }

    internal Task<bool> ReviewAsync(string title, string report, string action, Window? owner = null)
    {
        var dialog = new Window { Title = title, Width = 600, Height = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var accept = new Button { Content = action };
        var cancel = new Button { Content = "Cancel" };
        accept.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, accept } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        dialog.Content = new DockPanel { Margin = new global::Avalonia.Thickness(20), Children =
        {
            buttons, new ScrollViewer { Content = new SelectableTextBlock { Text = report, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap } }
        }};
        return dialog.ShowDialog<bool>(owner ?? this);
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

    private void CollectionExpand_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TreeNodeViewModel node })
        {
            ViewModel?.SetCollectionExpanded(node, !node.IsExpanded);
        }

        e.Handled = true;
    }

    private async void CollectionRows_KeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { SelectedNode: { } node } vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter when node.IsRequest:
                await vm.OpenRequestCommand.ExecuteAsync(node.Id);
                break;
            case Key.Enter when node.HasChildren:
                vm.SetCollectionExpanded(node, !node.IsExpanded);
                break;
            case Key.Right when node.HasChildren && !node.IsExpanded:
                vm.SetCollectionExpanded(node, true);
                break;
            case Key.Right when node.HasChildren:
                vm.SelectedNode = node.Children[0];
                CollectionRows.ScrollIntoView(vm.SelectedNode);
                break;
            case Key.Left when node.HasChildren && node.IsExpanded:
                vm.SetCollectionExpanded(node, false);
                break;
            case Key.Left when node.VisibleParent is not null:
                vm.SelectedNode = node.VisibleParent;
                CollectionRows.ScrollIntoView(vm.SelectedNode);
                break;
            default:
                return;
        }

        e.Handled = true;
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

    private async void ReviewTests_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null || sender is not MenuItem { Tag: TreeNodeViewModel node }) return;
        try
        {
            using var scope = App.Services.CreateScope();
            var request = await scope.ServiceProvider.GetRequiredService<ICollectionRepository>().GetRequestAsync(node.Id);
            if (request is null || PostmanTests.Read(request.Body, scope.ServiceProvider.GetRequiredService<ISecretProtector>()) is not { } tests)
            {
                ViewModel.StatusMessage = "No imported tests for this request.";
                return;
            }
            var report = new List<string> { tests.Summary };
            report.AddRange(tests.Assertions.Select(a => $"{a.Kind} {a.Path} = {a.Expected}"));
            report.AddRange(tests.Captures.Select(c => $"Capture {c.Path} as {c.Name}"));
            if (tests.UnsupportedEvents.Count > 0)
                report.Add("Original scripts may contain secrets. Testra never executes JavaScript.");
            if (await ReviewAsync("Imported tests", string.Join("\n", report), tests.UnsupportedEvents.Count > 0 ? "Reveal scripts" : "Close")
                && tests.UnsupportedEvents.Count > 0)
                await ReviewAsync("Unconverted events", string.Join("\n\n", tests.UnsupportedEvents), "Close");
        }
        catch (Exception) { ViewModel.StatusMessage = "Could not read imported tests."; }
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

    private Testra.Application.Features.Responses.ResponseSnapshot? _comparisonBaseline;

    private async void CompareResponse_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { SelectedTab: { LatestResponse: { } response } tab } vm)
            return;

        var dialog = new ResponseComparisonWindow(response, _comparisonBaseline);
        var selected = await dialog.ShowDialog<Testra.Application.Features.Scenarios.ScenarioAssertion?>(this);
        _comparisonBaseline = dialog.Baseline;
        if (selected is not null && ReferenceEquals(vm.SelectedTab, tab))
            vm.AddRequestToScenario(selected);
    }

    private async void ForgetOAuth_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { SelectedTab.OauthProfile: { Length: > 0 } profile } vm)
        {
            await App.Services.GetRequiredService<Testra.Application.Abstractions.Security.IOAuthTokens>().ForgetAsync(profile);
            vm.StatusMessage = "Local OAuth session cleared.";
        }
    }

    private void FindResponse_Click(object? sender, RoutedEventArgs e) => ShowResponseFind();

    private void ShowResponseFind()
    {
        if (ViewModel?.SelectedTab is not { } tab)
        {
            return;
        }

        tab.SelectedResponseTab = 1;
        ResponseFindBar.IsVisible = true;
        Dispatcher.UIThread.Post(() => ResponseFindText.Focus(), DispatcherPriority.Input);
    }

    private void ResponseFind_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FindNextResponseMatch();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ResponseFindBar.IsVisible = false;
            RawResponseText.Focus();
            e.Handled = true;
        }
    }

    private void ResponseFind_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (RawResponseText is { } preview)
        {
            preview.SelectionStart = 0;
            preview.SelectionEnd = 0;
        }
    }

    private void ResponseFindNext_Click(object? sender, RoutedEventArgs e) => FindNextResponseMatch();

    private void ResponseFindClose_Click(object? sender, RoutedEventArgs e)
    {
        ResponseFindBar.IsVisible = false;
        RawResponseText.Focus();
    }

    private void FindNextResponseMatch()
    {
        if (ViewModel is not { SelectedTab: { } tab } vm ||
            ResponseFindText.Text is not { Length: > 0 } needle)
        {
            return;
        }

        var body = tab.RawResponsePreview;
        var start = Math.Clamp(RawResponseText.SelectionEnd, 0, body.Length);
        var next = body.IndexOf(needle, start, StringComparison.OrdinalIgnoreCase);
        if (next < 0 && start > 0)
        {
            next = body.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
        }

        if (next < 0)
        {
            vm.StatusMessage = "No matches in the response preview.";
            return;
        }

        RawResponseText.CaretIndex = next;
        RawResponseText.SelectionStart = next;
        RawResponseText.SelectionEnd = next + needle.Length;
        vm.StatusMessage = $"Response match at character {next + 1}.";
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
