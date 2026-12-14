using System.ComponentModel;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;
using Testra.App.Avalonia.Services;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Features.Scenarios;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Interactivity;
using Testra.App.Avalonia.ViewModels;

namespace Testra.App.Avalonia.Views;

public partial class MainWindow
{
    private bool _collections = true;
    private double _railWidth = 270;
    private bool _showNarrowRail;
    private MainViewModel? _shellModel;

    private void InitializeShell()
    {
        AssistantToggle.IsVisible = App.Services.GetRequiredService<AiRollout>().Assistant;
        Closing += (_, _) => _copilot?.Cancel();
        DataContextChanged += (_, _) =>
        {
            if (_shellModel != null) _shellModel.PropertyChanged -= WorkspaceChanged;
            _shellModel = ViewModel;
            if (_shellModel != null) _shellModel.PropertyChanged += WorkspaceChanged;
        };
        SizeChanged += (_, _) => LayoutShell();
        Opened += (_, _) => LayoutShell();
    }

    private async void WorkspaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not MainViewModel vm) return;
        if (e.PropertyName is nameof(vm.WorkspaceId) or nameof(vm.SelectedTab) or nameof(vm.ModelLabel)
            or nameof(vm.SelectedEnvironment) or nameof(vm.WorkbenchMode))
        {
            if (e.PropertyName == nameof(vm.WorkspaceId)) _copilotPanel?.ForgetUndo();
            if (AssistantHost.IsVisible || e.PropertyName == nameof(vm.WorkspaceId)) _copilot?.Refresh();
        }
        if (e.PropertyName is nameof(vm.WorkbenchMode) or nameof(vm.IsHistoryOpen) or nameof(vm.IsBusy))
        {
            _showNarrowRail = false;
            LayoutShell();
            if (vm.IsHome && !vm.IsBusy && HomeHost.Content is HomeView home)
                await home.RefreshAsync(vm);
        }
    }

    private void LayoutShell()
    {
        if (ViewModel is not { } vm || Bounds.Width < 1) return;
        // Wait for the startup preference and restored session before constructing either surface.
        if (vm.WorkspaceId != Guid.Empty && !vm.IsBusy)
        {
            if (vm.IsHome) HomeHost.Content ??= new HomeView();
            if (vm.IsScenarioMode) ScenarioHost.Content ??= new ScenarioWorkbench();
        }
        var rail = WorkspaceGrid.ColumnDefinitions[0];
        if (CollectionPane.IsVisible && rail.ActualWidth >= 225) _railWidth = rail.ActualWidth;
        var available = Bounds.Width - 100 - (vm.IsHistoryOpen ? 322 : 0);
        var overlay = Bounds.Width < 1160 || vm.IsHistoryOpen;
        var docked = AssistantHost.IsVisible && !overlay;
        var column = Shell.ColumnDefinitions[3];
        if (column.ActualWidth >= 320) _panelWidth = column.ActualWidth;
        column.MinWidth = docked ? 340 : 0;
        column.MaxWidth = docked ? Math.Min(640, Bounds.Width - 800) : 0;
        column.Width = new GridLength(docked ? Math.Clamp(_panelWidth, 340, column.MaxWidth) : 0);
        Shell.ColumnDefinitions[2].Width = new GridLength(docked ? 8 : 0);
        AssistantSplitter.IsVisible = docked;
        Grid.SetColumn(AssistantHost, overlay ? 1 : 3);
        AssistantHost.HorizontalAlignment = overlay ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Stretch;
        AssistantHost.Width = overlay ? 380 : double.NaN;
        if (docked) available -= column.Width.Value + 8;
        var narrow = available < 940;
        var visible = !vm.IsHome && (narrow ? _showNarrowRail : _collections);
        rail.MinWidth = visible ? 225 : 0;
        rail.MaxWidth = visible ? Math.Max(225, available - 580) : 0;
        rail.Width = new GridLength(visible ? Math.Clamp(_railWidth, 225, rail.MaxWidth) : 0);
        WorkspaceGrid.ColumnDefinitions[1].Width = new GridLength(visible ? 8 : 0);
        CollectionPane.IsVisible = CollectionSplit.IsVisible = visible;
        Grid.SetColumn(HistoryDrawer, available < 610 ? 2 : 3);
        HistoryDrawer.HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right;
    }

    internal void PrepareFailure(ScenarioStepResultViewModel result, string diagnosis, string history)
    {
        PrepareSuggestion("Explain this failure. Cite the numbered evidence for each observed fact. " +
            "Separate possible causes from missing evidence. A timing difference or changed sample alone " +
            "does not prove causation. Suggest the smallest correction without weakening checks.");
        _copilot?.AttachFailure(result, diagnosis, history);
    }

    internal bool HasAssistant => AssistantToggle.IsVisible;
    private CopilotViewModel? _copilot;
    private CopilotPanel? _copilotPanel;
    private double _panelWidth = 384;
    private IInputElement? _returnFocus;

    private void OpenCopilot()
    {
        if (!AssistantToggle.IsVisible || ViewModel is not { } vm) return;
        _returnFocus = FocusManager?.GetFocusedElement();
        _copilot ??= new CopilotViewModel(vm, App.Services.GetRequiredService<IMediator>(),
            App.Services.GetRequiredService<WorkspaceAiPolicy>(), new ConversationStore(
                App.Services.GetRequiredService<IAppDataPathProvider>(), App.Services.GetRequiredService<ISecretProtector>()));
        _copilotPanel ??= new CopilotPanel { DataContext = _copilot };
        _copilot.Refresh();
        AssistantHost.Child = _copilotPanel;
        AssistantHost.IsVisible = true;
        LayoutShell();
        Dispatcher.UIThread.Post(_copilotPanel.FocusQuestion);
    }

    internal void CloseCopilot()
    {
        _copilot?.Cancel();
        AssistantHost.IsVisible = false;
        AssistantHost.Child = null;
        _copilotPanel?.ForgetUndo();
        _copilotPanel = null;
        LayoutShell();
        if (_returnFocus?.Focus() != true) AssistantToggle.Focus();
        _returnFocus = null;
    }

    internal async Task ShowSourceAsync(EvidenceRef source, RequestTabViewModel? target, ScenarioStepResultViewModel? step)
    {
        bool runSource = source.Source is "Last run" or "Failure" or "Baseline";
        if (source.Source == "Last answer" || (runSource ?
            step == null || ViewModel?.Scenario.Results.Contains(step) != true :
            target == null || ViewModel?.OpenTabs.Contains(target) != true))
        {
            await ReviewAsync($"Archived source {source.Id} · {source.Source}", source.Text, "Done");
            return;
        }
        if (!await ReviewAsync($"Source {source.Id} · {source.Source}", source.Text, "Go to source")) return;
        if (Bounds.Width < 1160) CloseCopilot();
        if (!runSource && target != null && ViewModel?.OpenTabs.Contains(target) == true)
            ViewModel.SelectedTab = target;
        if (runSource)
        {
            Navigate("Scenarios");
            Dispatcher.UIThread.Post(() =>
            {
                var row = ScenarioHost.GetVisualDescendants().OfType<Border>()
                    .FirstOrDefault(b => b.Focusable && ReferenceEquals(b.DataContext, step));
                row?.BringIntoView();
                row?.Focus();
            }, DispatcherPriority.Loaded);
        }
        else if (source.Source == "Collection")
        {
            Navigate("API client");
            if (!CollectionPane.IsVisible) Navigate("Collections");
            CollectionRows.Focus();
        }
        else if (source.Source != "Last answer")
        {
            Navigate("API client");
            if (source.Source == "Response" && ViewModel?.SelectedTab is { } tab)
            {
                tab.SelectedResponseTab = 1;
                Dispatcher.UIThread.Post(() => RawResponseText.Focus());
            }
            else Dispatcher.UIThread.Post(() => UrlEditor?.Focus(), DispatcherPriority.Loaded);
        }
    }

    internal Task<bool> ConfirmDescriptionAsync() =>
        ReviewAsync("Replace the current goal?", "Only the scenario description will change. Your plan stays intact.", "Replace goal");

    private void Home_Click(object? sender, RoutedEventArgs e) => Navigate("Home");
    private void Client_Click(object? sender, RoutedEventArgs e) => Navigate("API client");
    private void Scenarios_Click(object? sender, RoutedEventArgs e) => Navigate("Scenarios");
    private void NewScratch_Click(object? sender, RoutedEventArgs e) => Navigate("New request");
    private void Collections_Click(object? sender, RoutedEventArgs e) => Navigate("Collections");
    private void Assistant_Click(object? sender, RoutedEventArgs e) => Navigate("Copilot");

    internal void Navigate(string command)
    {
        if (ViewModel is not { } vm) return;
        var args = new RoutedEventArgs();
        switch (command)
        {
            case "Copilot":
                if (AssistantHost.IsVisible) CloseCopilot();
                else OpenCopilot();
                break;
            case "Home": vm.WorkbenchMode = WorkbenchMode.Home; break;
            case "New request":
                vm.OpenScratchTabCommand.Execute(null);
                vm.ShowRequestCommand.Execute(null);
                break;
            case "Test Studio": Studio_Click(this, args); break;
            case "API client": vm.ShowRequestCommand.Execute(null); break;
            case "Scenarios": vm.ShowScenarioCommand.Execute(null); break;
            case "Collections":
                var home = vm.IsHome;
                if (home) vm.ShowRequestCommand.Execute(null);
                vm.IsHistoryOpen = false;
                if (Bounds.Width - Shell.ColumnDefinitions[3].Width.Value < 1048) _showNarrowRail = !_showNarrowRail;
                else _collections = home || !_collections;
                LayoutShell();
                break;
            case "History": ToggleHistory_Click(this, args); break;
            case "Import OpenAPI": ImportOpenApi_Click(this, args); break;
            case "Import Postman": Import_Click(this, args); break;
            case "Settings": Settings_Click(this, args); break;
            case "Environments": ManageEnvironments_Click(this, args); break;
            case "Find request": FindRequest_Click(this, args); break;
        }
    }

    private async void Palette_Click(object? sender, RoutedEventArgs e)
    {
        string[] commands = [.. (AssistantToggle.IsVisible ? new[] { "Copilot" } : Array.Empty<string>()), "Home", "New request", "Find request", "API client", "Scenarios", "Test Studio",
            "Collections", "History", "Import Postman", "Import OpenAPI", "Environments", "Settings" ];
        var search = new TextBox { PlaceholderText = "Search commands…" };
        var list = new ListBox { ItemsSource = commands, SelectedIndex = 0 };
        var dialog = new Window { Title = "Command palette", Width = 500, Height = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        DockPanel.SetDock(search, Dock.Top);
        dialog.Content = new DockPanel { Margin = new global::Avalonia.Thickness(14), Children = { search, list } };
        search.TextChanged += (_, _) =>
        {
            list.ItemsSource = commands.Where(c => c.Contains(search.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)).ToArray();
            list.SelectedIndex = list.ItemCount > 0 ? 0 : -1;
        };
        dialog.Opened += (_, _) => search.Focus();
        list.DoubleTapped += (_, _) => dialog.Close(list.SelectedItem);
        dialog.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Escape) dialog.Close();
            else if (key.Key == Key.Enter) dialog.Close(list.SelectedItem);
            else if (key.Key is Key.Up or Key.Down && list.ItemCount > 0 && search.IsFocused)
            {
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + (key.Key == Key.Down ? 1 : -1), 0, list.ItemCount - 1);
                list.ScrollIntoView(list.SelectedIndex);
            }
            else return;
            key.Handled = true;
        };
        if (await dialog.ShowDialog<string?>(this) is { } command) Navigate(command);
    }
}
