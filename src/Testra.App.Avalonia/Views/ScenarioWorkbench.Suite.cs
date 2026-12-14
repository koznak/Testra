using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class ScenarioWorkbench
{
    private async void OpenSuite_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.Scenario.IsBusy ||
            TopLevel.GetTopLevel(this) is not MainWindow owner) return;
        try
        {
            var selected = await owner.StorageProvider.OpenFilePickerAsync(new()
                { Title = "Open suite.json", AllowMultiple = false });
            if (selected.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
            if (new FileInfo(path).Length > 1048576) throw new InvalidDataException("Manifest exceeds 1 MiB.");
            var manifest = await File.ReadAllTextAsync(path);
            var entries = SuiteFile.Read(manifest).Value ?? throw new InvalidDataException("Invalid suite manifest.");
            var list = new ListBox { ItemsSource = entries.Select(entry => entry.Path).ToArray(), SelectedIndex = 0 };
            var open = new Button { Content = "Review selected scenario" };
            var panel = new DockPanel { Margin = new Thickness(14) };
            DockPanel.SetDock(open, Dock.Bottom);
            panel.Children.Add(open);
            panel.Children.Add(list);
            var dialog = new Window { Title = "Suite scenarios", Content = panel, Width = 520, Height = 380,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            open.Click += (_, _) => dialog.Close(list.SelectedItem);
            if (await dialog.ShowDialog<string?>(owner) is not { } entry) return;
            if (!StudioSuite.IsLocalEntry(entry)) throw new InvalidDataException("Choose a local .testra.json entry.");
            var file = new FileInfo(Path.Combine(Path.GetDirectoryName(path)!, entry));
            if (file.LinkTarget != null || file.Length > 8388608)
                throw new InvalidDataException("Choose a regular scenario file up to 8 MiB.");
            var plan = StudioSuite.Reopen(manifest, entry, await File.ReadAllTextAsync(file.FullName));
            if (await owner.ReviewAsync("Replace current scenario?", ScenarioFile.Write(plan), "Open draft") &&
                !vm.Scenario.IsBusy) vm.Scenario.LoadPlan(plan);
        }
        catch (InvalidDataException ex) { vm.Scenario.Message = ex.Message; }
        catch (Exception) { vm.Scenario.Message = "Cannot read the suite or its scenario file."; }
    }
}
