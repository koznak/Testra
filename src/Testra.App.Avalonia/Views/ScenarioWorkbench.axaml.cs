using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class ScenarioWorkbench : UserControl
{
    public ScenarioWorkbench()
    {
        InitializeComponent();
    }

    private async void RunScenario_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && viewModel.RunScenarioCommand.CanExecute(null))
        {
            await viewModel.RunScenarioCommand.ExecuteAsync(
                (Func<string, CancellationToken, Task<bool>>)ConfirmOriginAsync);
        }
    }

    private Task<bool> ConfirmOriginAsync(string origin, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (cancellationToken.IsCancellationRequested || TopLevel.GetTopLevel(this) is not Window owner)
            {
                return false;
            }

            var approve = new Button { Content = "Send request" };
            var cancel = new Button { Content = "Cancel", IsCancel = true };
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
            };
            buttons.Children.Add(cancel);
            buttons.Children.Add(approve);
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
            panel.Children.Add(new TextBlock
            {
                Text = $"Allow the scenario to send this request to {origin}?",
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
            });
            panel.Children.Add(buttons);
            var dialog = new Window
            {
                Title = "Confirm scenario destination",
                Width = 460,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = panel
            };
            approve.Click += (_, _) => dialog.Close(true);
            cancel.Click += (_, _) => dialog.Close(false);
            using var registration = cancellationToken.Register(() =>
                Dispatcher.UIThread.Post(() => { if (dialog.IsVisible) dialog.Close(false); }));
            return await dialog.ShowDialog<bool>(owner);
        });

    private async void OpenScenario_Click(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as MainViewModel)?.Scenario is not { IsBusy: false } scenario) return;
        if (TopLevel.GetTopLevel(this) is not { StorageProvider: var storage }) return;
        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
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
        if ((DataContext as MainViewModel)?.Scenario is not { IsBusy: false } scenario) return;
        var result = scenario.BuildPlan();
        if (!result.Succeeded || result.Value is not { } plan)
        {
            scenario.Message = result.Error;
            return;
        }

        if (TopLevel.GetTopLevel(this) is not { StorageProvider: var storage }) return;
        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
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
}
