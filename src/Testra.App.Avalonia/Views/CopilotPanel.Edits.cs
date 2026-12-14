using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.App.Avalonia.Views;

public partial class CopilotPanel
{
    private sealed record Fields(string Name, HttpMethodType Method, string Url, string Body, BodyMode Mode)
    {
        public static Fields Read(RequestTabViewModel tab) =>
            new(tab.Name, tab.Method, tab.Url, tab.BodyContent, tab.BodyMode);

        public string Get(string field) => field switch
        {
            "name" => Name, "method" => Method.ToString(), "url" => Url, "body" => Body,
            _ => throw new ArgumentException(nameof(field))
        };

        public Fields With(ProposedChange change) => change.Field switch
        {
            "name" => this with { Name = change.Value },
            "method" => this with { Method = Enum.Parse<HttpMethodType>(change.Value, true) },
            "url" => this with { Url = change.Value },
            "body" => this with { Body = change.Value, Mode = Mode == BodyMode.None ? BodyMode.Raw : Mode },
            _ => throw new ArgumentException(nameof(change))
        };

        public void Write(RequestTabViewModel tab)
        {
            tab.Name = Name;
            tab.Method = Method;
            tab.Url = Url;
            tab.BodyMode = Mode;
            tab.BodyContent = Body;
        }
    }

    private (WeakReference<RequestTabViewModel> Tab, long Revision, Fields Before)? _undo;

    internal void ForgetUndo()
    {
        _undo = null;
        UndoButton.IsVisible = false;
    }

    private void Undo_Click(object? sender, RoutedEventArgs e)
    {
        if (_undo is { } undo && undo.Tab.TryGetTarget(out var target) &&
            Shell.DataContext is MainViewModel vm && target == vm.SelectedTab &&
            !target.IsSending && undo.Revision == target.Revision)
        {
            undo.Before.Write(target);
            Model.Refresh(true);
            Model.Status = "Restored the previous fields.";
            ForgetUndo();
        }
        else Model.Status = "Undo requires the unchanged edited tab.";
    }

    private async Task ReviewEdits(MainWindow owner, MainViewModel vm, RequestTabViewModel target,
        AssistantProposal proposal, Func<bool> current)
    {
        const string stale = "Request or environment changed. Ask again for a new proposal.";
        if (!current()) { Model.Status = stale; return; }
        var before = Fields.Read(target);
        if (proposal.Changes.Any(c => c.Field == "body") &&
            (before.Mode == BodyMode.FormUrlEncoded || before.Body.Length > 65536))
        {
            Model.Status = "Form or large body replacement requires manual editing.";
            return;
        }
        var dialog = new Window { Title = "Review request edits", Width = 600, Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var list = new StackPanel { Spacing = 8 };
        var choices = new List<(CheckBox Box, ProposedChange Change)>();
        foreach (var change in proposal.Changes)
        {
            var box = new CheckBox { Content = change.Field, IsChecked = change.Field != "url" };
            choices.Add((box, change));
            list.Children.Add(box);
            foreach (var line in new[] { "Before   " + before.Get(change.Field), "After      " + change.Value })
                list.Children.Add(new SelectableTextBlock { Text = AiPrivacy.Mask(line), TextWrapping = TextWrapping.Wrap });
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var label in new[] { "Reject", "Open copy", "Apply selected" })
        {
            var button = new Button { Content = label };
            button.Click += (_, _) => dialog.Close(label);
            buttons.Children.Add(button);
        }
        var grid = new Grid { RowDefinitions = new("Auto,*,Auto"), Margin = new Thickness(20), RowSpacing = 12 };
        grid.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap,
            Text = "Review selected fields. A new URL keeps existing headers and authentication. Check the destination before sending. Save copies with the editor’s Save command." });
        var scroll = new ScrollViewer { Content = list };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(scroll);
        grid.Children.Add(buttons);
        dialog.Content = grid;
        var action = await dialog.ShowDialog<string?>(owner);
        if (action is not ("Apply selected" or "Open copy") || !choices.Any(c => c.Box.IsChecked == true))
        { Model.Status = "No changes applied."; return; }
        if (!current() || before != Fields.Read(target)) { Model.Status = stale; return; }
        var after = choices.Where(c => c.Box.IsChecked == true).Aggregate(before, (fields, c) => fields.With(c.Change));
        if (action == "Open copy")
        {
            var session = target.CaptureSessionTab(true);
            vm.OpenScratchTabCommand.Execute(null);
            target = vm.SelectedTab!;
            target.RestoreSessionDraft(session with { RequestId = null, IsDirty = true }, session.Draft!);
            after = after with { Name = after.Name + " (copy)" };
        }
        try { after.Write(target); }
        catch (Exception)
        {
            before.Write(target);
            Model.Status = "Unable to apply changes. Previous fields restored.";
            return;
        }
        _undo = (new(target), target.Revision, before);
        UndoButton.IsVisible = true;
        Model.Refresh(true);
        Model.Status = "Applied locally. Review before saving or sending.";
    }
}
