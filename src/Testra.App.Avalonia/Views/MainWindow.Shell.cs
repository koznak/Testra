using System.ComponentModel;
using Avalonia.Controls;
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
        AssistantToggle.IsVisible = false;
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
        if (vm.IsHome && HomeHost.Content == null) HomeHost.Content = new HomeView();
        var rail = WorkspaceGrid.ColumnDefinitions[0];
        if (CollectionPane.IsVisible && rail.ActualWidth >= 225) _railWidth = rail.ActualWidth;
        var available = Bounds.Width - 100 - (vm.IsHistoryOpen ? 322 : 0);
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
            case "Home": vm.WorkbenchMode = WorkbenchMode.Home; break;
            case "New request":
                vm.OpenScratchTabCommand.Execute(null);
                vm.ShowRequestCommand.Execute(null);
                break;
            case "API client": vm.ShowRequestCommand.Execute(null); break;
            case "Scenarios": vm.ShowScenarioCommand.Execute(null); break;
            case "Collections":
                var home = vm.IsHome;
                if (home) vm.ShowRequestCommand.Execute(null);
                vm.IsHistoryOpen = false;
                if (Bounds.Width < 1040) _showNarrowRail = !_showNarrowRail;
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
        var commands = new[] { "Home", "New request", "Find request", "API client", "Scenarios",
            "Collections", "History", "Import Postman", "Import OpenAPI", "Environments", "Settings" };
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
