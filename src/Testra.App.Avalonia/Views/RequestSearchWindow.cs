using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Testra.App.Avalonia.ViewModels;

namespace Testra.App.Avalonia.Views;

internal sealed class RequestSearchWindow : Window
{
    private readonly SearchItem[] _requests;
    private readonly TextBox _search = new() { PlaceholderText = "Request name, folder, or method" };
    private readonly ListBox _results = new();
    private readonly TextBlock _empty = new() { Text = "No matching requests" };

    public RequestSearchWindow(IEnumerable<TreeNodeViewModel> tree)
    {
        _requests = CollectRequests(tree, string.Empty).ToArray();
        Title = "Find request";
        Width = 540;
        Height = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var content = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 8,
            Margin = new Thickness(16)
        };
        _search.SetValue(global::Avalonia.Automation.AutomationProperties.NameProperty, "Find request");
        Grid.SetRow(_results, 1);
        Grid.SetRow(_empty, 1);
        content.Children.Add(_search);
        content.Children.Add(_results);
        content.Children.Add(_empty);
        Content = content;

        Opened += (_, _) => _search.Focus();
        _search.TextChanged += (_, _) => Filter();
        _results.DoubleTapped += (_, _) => OpenSelected();
        AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        Filter();
    }

    private void Filter()
    {
        var words = (_search.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = _requests.Where(item =>
            words.All(word => item.Label.Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
        _results.ItemsSource = matches;
        _results.SelectedIndex = matches.Length == 0 ? -1 : 0;
        _empty.IsVisible = matches.Length == 0;
        _results.IsVisible = matches.Length != 0;
    }

    private void HandleKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close(null);
                break;
            case Key.Enter:
                OpenSelected();
                break;
            case Key.Up when _search.IsFocused && _results.SelectedIndex > 0:
                _results.SelectedIndex--;
                _results.ScrollIntoView(_results.SelectedIndex);
                break;
            case Key.Down when _search.IsFocused && _results.SelectedIndex + 1 < _results.ItemCount:
                _results.SelectedIndex++;
                _results.ScrollIntoView(_results.SelectedIndex);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OpenSelected()
    {
        if (_results.SelectedItem is SearchItem item)
        {
            Close(item.Id);
        }
    }

    private static IEnumerable<SearchItem> CollectRequests(IEnumerable<TreeNodeViewModel> nodes, string parent)
    {
        foreach (var node in nodes)
        {
            var path = parent.Length == 0 ? node.Name : $"{parent} / {node.Name}";
            if (node.IsRequest)
            {
                yield return new SearchItem(node.Id, $"{node.MethodLabel}  {path}");
            }

            foreach (var child in CollectRequests(node.Children, path))
            {
                yield return child;
            }
        }
    }

    private sealed record SearchItem(Guid Id, string Label)
    {
        public override string ToString() => Label;
    }
}
