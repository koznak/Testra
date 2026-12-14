using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class CopilotPanel : UserControl
{
    private MainWindow Shell => (MainWindow)TopLevel.GetTopLevel(this)!;
    private CopilotViewModel Model => (CopilotViewModel)DataContext!;

    public CopilotPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPanelKey, RoutingStrategies.Tunnel);
    }

    public void FocusQuestion() => QuestionBox.Focus();

    private void OnPanelKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (Model.Busy) Model.Cancel();
            else Shell.CloseCopilot();
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Shell.CloseCopilot();
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Model.Cancel();
    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        Model.Pinned = false;
        Model.Refresh(true);
    }

    private void Settings_Click(object? sender, RoutedEventArgs e) => Shell.Navigate("Settings");
    private void History_Click(object? sender, RoutedEventArgs e) =>
        Model.SetHistory(((CheckBox)sender!).IsChecked == true);

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatTurn turn }) Model.Delete(turn);
    }

    private void Clear_Click(object? sender, RoutedEventArgs e) => Model.Clear();

    private void Suggest_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string source } button) return;
        var chip = Model.Sources.FirstOrDefault(c => c.Label == source);
        if (chip == null)
        {
            Model.Status = $"No {source.ToLowerInvariant()} available. Open a request or run a scenario, then refresh context.";
            return;
        }
        chip.Included = true;
        Model.Intent = source == "Response" ? AssistantIntent.Suggest : AssistantIntent.Ask;
        Model.Question = button.Content?.ToString() ?? "";
        QuestionBox.Focus();
    }

    private async void Draft_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell.DataContext is not MainViewModel vm || vm.Scenario.IsBusy) return;
        if (Model.Question.Trim() is { Length: > 0 } text)
        {
            if (vm.Scenario.Description.Length > 0 && text != vm.Scenario.Description &&
                !await Shell.ConfirmDescriptionAsync()) return;
            vm.Scenario.Description = text;
        }
        Shell.Navigate("Scenarios");
        Shell.CloseCopilot();
        vm.StatusMessage = "Review your goal and use Draft to build the plan.";
    }

    private async void Source_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EvidenceRef source })
            await Shell.ShowSourceAsync(source);
    }

    private async void Ask_Click(object? sender, RoutedEventArgs e) => await AskAsync();

    internal async Task AskAsync()
    {
        if (Model.Busy) return;
        if (!Model.HasModel) { Shell.Navigate("Settings"); return; }
        if (string.IsNullOrWhiteSpace(Model.Question)) { FocusQuestion(); return; }
        var owner = Shell;
        var vm = (MainViewModel)owner.DataContext!;
        var target = vm.SelectedTab;
        var revision = target?.Revision;
        var environment = vm.SelectedEnvironment;
        var proposal = await Model.AskAsync((request, token) =>
            Dispatcher.UIThread.InvokeAsync(async () => !token.IsCancellationRequested &&
                await owner.ReviewAsync("Review Copilot prompt",
                    $"{request.Model} · {request.Endpoint}\n\nCheck for sensitive data before sharing.\n\n{request.UserPrompt}\n\nSystem instructions\n{request.SystemPrompt}",
                    "Send to model")));
        if (proposal == null || !IsVisible) return;
        Conversation.ScrollIntoView(Model.Turns.Count - 1);
        QuestionBox.Focus();
        if (proposal.Changes.Length > 0 && target != null)
            await ReviewEdits(owner, vm, target, proposal, () => target.Revision == revision &&
                environment == vm.SelectedEnvironment && target == vm.SelectedTab && !target.IsSending &&
                !target.IsDeferred && TopLevel.GetTopLevel(this) == owner);
    }
}
