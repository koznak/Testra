using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class ScenarioWorkbench : UserControl
{
    public ScenarioWorkbench()
    {
        InitializeComponent();
    }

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
