using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.App.Avalonia.Services;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Features.Scenarios;
using Testra.Application.Features.Settings;

namespace Testra.App.Avalonia.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IMediator _mediator;

    public SettingsViewModel(IMediator mediator)
    {
        _mediator = mediator;
    }

    public IReadOnlyList<string> AvailableThemes => ThemeService.AvailableThemes;

    public IReadOnlyList<string> StartupViews { get; } = ["Scenario", "Request"];

    [ObservableProperty] private string _startupView = "Scenario";
    [ObservableProperty] private string _theme = "Dark";
    [ObservableProperty] private int _requestTimeoutSeconds = 30;
    [ObservableProperty] private bool _validateSsl = true;
    [ObservableProperty] private long _maxResponseBodyBytes = 2 * 1024 * 1024;
    [ObservableProperty] private bool _followRedirects = true;
    [ObservableProperty] private bool _llmStreaming;
    [ObservableProperty] private int _llmTimeoutSeconds = 90;
    [ObservableProperty] private string _llmBaseUrl = string.Empty;
    [ObservableProperty] private string _llmModel = string.Empty;
    [ObservableProperty] private string _llmApiKey = string.Empty;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _messageIsError;
    [ObservableProperty] private bool _isTesting;

    public string TestConnectionLabel => IsTesting ? "Testing…" : "Test connection";

    public bool ShowSuccessMessage => !IsTesting && !MessageIsError;

    public bool ShowErrorMessage => !IsTesting && MessageIsError;

    public async Task LoadAsync()
    {
        var result = await _mediator.SendAsync(new GetSettingsQuery());
        if (!result.Succeeded || result.Value is null)
        {
            Message = result.Error;
            return;
        }

        Theme = NormalizeTheme(result.Value.Theme);
        StartupView = result.Value.StartupView;
        RequestTimeoutSeconds = result.Value.RequestTimeoutSeconds;
        ValidateSsl = result.Value.ValidateSsl;
        MaxResponseBodyBytes = result.Value.MaxResponseBodyBytes;
        FollowRedirects = result.Value.FollowRedirects;
        LlmBaseUrl = result.Value.LlmBaseUrl;
        LlmModel = result.Value.LlmModel;
        LlmStreaming = result.Value.LlmStreaming;
        LlmTimeoutSeconds = result.Value.LlmTimeoutSeconds;
        LlmApiKey = result.Value.LlmApiKey;
        ThemeService.Apply(Theme);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        Theme = NormalizeTheme(Theme);
        var result = await _mediator.SendAsync(new SaveSettingsCommand(
            Theme,
            RequestTimeoutSeconds,
            ValidateSsl,
            MaxResponseBodyBytes,
            FollowRedirects,
            LlmBaseUrl,
            LlmModel,
            LlmApiKey,
            StartupView, LlmStreaming, LlmTimeoutSeconds));

        MessageIsError = !result.Succeeded;
        if (result.Succeeded)
        {
            ThemeService.Apply(Theme);
            Message = "Settings saved";
        }
        else
        {
            Message = result.Error;
        }
    }

    private bool CanTestConnection() => !IsTesting;

    [RelayCommand(CanExecute = nameof(CanTestConnection))]
    private async Task TestConnectionAsync()
    {
        IsTesting = true;
        MessageIsError = false;
        Message = "Testing the model…";
        try
        {
            var result = await _mediator.SendAsync(new TestLlmConnectionCommand(LlmBaseUrl, LlmModel, LlmApiKey, LlmStreaming, LlmTimeoutSeconds));
            MessageIsError = !result.Succeeded;
            Message = result.Succeeded ? "The model responded." : result.Error;
        }
        finally
        {
            IsTesting = false;
        }
    }

    partial void OnIsTestingChanged(bool value)
    {
        OnPropertyChanged(nameof(TestConnectionLabel));
        OnPropertyChanged(nameof(ShowSuccessMessage));
        OnPropertyChanged(nameof(ShowErrorMessage));
        TestConnectionCommand.NotifyCanExecuteChanged();
    }

    partial void OnMessageIsErrorChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowSuccessMessage));
        OnPropertyChanged(nameof(ShowErrorMessage));
    }

    partial void OnThemeChanged(string value) => ThemeService.Apply(NormalizeTheme(value));

    private static string NormalizeTheme(string? theme) =>
        ThemeService.IsLight(theme) ? "Light" : "Dark";
}
