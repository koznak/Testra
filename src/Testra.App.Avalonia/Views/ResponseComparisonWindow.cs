using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Testra.Application.Features.Responses;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

internal sealed class ResponseComparisonWindow : Window
{
    private static readonly JsonSerializerOptions SnapshotOptions = new(JsonSerializerDefaults.Web);
    private static readonly FilePickerFileType SnapshotType = new("Testra response") { Patterns = ["*.response.json"] };
    private readonly ResponseSnapshot _current;
    private readonly TextBox _ignored = new() { PlaceholderText = "Ignore JSON paths, e.g. $.timestamp" };
    private readonly TextBox _headers = new() { Text = "Content-Type, ETag", PlaceholderText = "Compare headers" };
    private readonly ListBox _differences = new() { MaxHeight = 210 };
    private readonly TextBox _before = ValueBox();
    private readonly TextBox _after = ValueBox();
    private readonly TextBlock _message = new();
    private readonly Button _compare = new() { Content = "Compare" };
    private readonly Button _save = new() { Content = "Save baseline" };
    private readonly Button _assertion = new() { Content = "Add baseline assertion to scenario", IsEnabled = false };
    private IReadOnlyList<ResponseDifference> _rows = [];

    public ResponseSnapshot? Baseline { get; private set; }

    public ResponseComparisonWindow(ResponseSnapshot current, ResponseSnapshot? baseline, string? ignoredPath = null)
    {
        _ignored.Text = ignoredPath;
        _current = current;
        Baseline = baseline;
        Title = "Compare responses";
        Width = 1000;
        Height = 720;
        MinWidth = 680;
        MinHeight = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var capture = new Button { Content = "Capture current as baseline" };
        var open = new Button { Content = "Open baseline" };
        var close = new Button { Content = "Close", IsCancel = true };
        var actions = new WrapPanel { Children = { capture, open, _save, _compare } };
        var filters = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        filters.Children.Add(_ignored);
        Grid.SetColumn(_headers, 1);
        filters.Children.Add(_headers);
        var sideBySide = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        var before = PanelFor("Baseline", _before);
        var after = PanelFor("Current", _after);
        Grid.SetColumn(after, 1);
        sideBySide.Children.Add(before);
        sideBySide.Children.Add(after);
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right, Children = { _assertion, close } };
        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto"), RowSpacing = 8,
            Margin = new Thickness(16)
        };
        var controls = new Control[] { actions, filters, _message, _differences, sideBySide, bottom };
        for (var index = 0; index < controls.Length; index++)
        {
            Grid.SetRow(controls[index], index);
            layout.Children.Add(controls[index]);
        }
        Content = layout;

        Opened += async (_, _) => await CompareAsync();
        capture.Click += async (_, _) => { Baseline = _current; await CompareAsync(); };
        open.Click += async (_, _) => await OpenBaselineAsync();
        _save.Click += async (_, _) => await SaveBaselineAsync();
        _compare.Click += async (_, _) => await CompareAsync();
        close.Click += (_, _) => Close(null);
        _assertion.Click += (_, _) => Close(Selected()?.Assertion);
        _differences.SelectionChanged += (_, _) => ShowSelected();
    }

    private async Task CompareAsync()
    {
        var baseline = Baseline;
        _save.IsEnabled = baseline is not null;
        _compare.IsEnabled = false;
        _rows = [];
        _differences.ItemsSource = Array.Empty<string>();
        ShowSelected();
        if (baseline is null)
        {
            _message.Text = "Capture this response as a baseline, send another request, then reopen Compare.";
            return;
        }

        var ignored = Split(_ignored.Text).ToHashSet(StringComparer.Ordinal);
        var headers = Split(_headers.Text);
        _message.Text = "Comparing responses…";
        try
        {
            var result = await Task.Run(() => ResponseComparer.Compare(baseline, _current, ignored, headers));
            if (!ReferenceEquals(baseline, Baseline)) return;
            _rows = result.Differences;
            _differences.ItemsSource = _rows.Select(row => row.Label).ToArray();
            _differences.SelectedIndex = _rows.Count > 0 ? 0 : -1;
            _message.Text = result.Note;
        }
        finally
        {
            _compare.IsEnabled = true;
        }
    }

    private async Task OpenBaselineAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a saved response baseline", FileTypeFilter = [SnapshotType]
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            var file = await JsonSerializer.DeserializeAsync<SnapshotFile>(stream, SnapshotOptions);
            if (file is not { Version: 1, Response: { Body: not null, Headers: not null } snapshot } ||
                snapshot.Headers.Any(h => h is null || h.Name is null || h.Value is null))
            {
                _message.Text = "Invalid Testra response snapshot.";
                return;
            }
            Baseline = snapshot;
            await CompareAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _message.Text = "Could not read the response snapshot.";
        }
    }

    private async Task SaveBaselineAsync()
    {
        if (Baseline is not { } baseline) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save baseline with response body", SuggestedFileName = "baseline.response.json",
            FileTypeChoices = [SnapshotType], ShowOverwritePrompt = true
        });
        if (file is null) return;
        var allowed = Split(_headers.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var safeHeaders = baseline.Headers.Where(header => allowed.Contains(header.Name) &&
            !header.Name.Contains("authorization", StringComparison.OrdinalIgnoreCase) &&
            !header.Name.Contains("cookie", StringComparison.OrdinalIgnoreCase)).ToArray();
        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await JsonSerializer.SerializeAsync(stream, new SnapshotFile(1, baseline with { Headers = safeHeaders }), SnapshotOptions);
            _message.Text = "Baseline saved. The file contains the response body and selected headers.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _message.Text = "Could not save the response snapshot.";
        }
    }

    private ResponseDifference? Selected() => _differences.SelectedIndex is var index &&
        index >= 0 && index < _rows.Count ? _rows[index] : null;

    private void ShowSelected()
    {
        var entry = Selected();
        _before.Text = entry is null ? "" : entry.Baseline ?? "(absent)";
        _after.Text = entry is null ? "" : entry.Current ?? "(absent)";
        _assertion.IsEnabled = entry?.Assertion is ScenarioAssertion;
    }

    private static string[] Split(string? source) =>
        (source ?? "").Split([',', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static TextBox ValueBox() => new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
    };

    private static Grid PanelFor(string title, TextBox value)
    {
        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 4 };
        Grid.SetRow(value, 1);
        panel.Children.Add(new TextBlock { Text = title });
        panel.Children.Add(value);
        return panel;
    }

    private sealed record SnapshotFile(int Version, ResponseSnapshot Response);
}
