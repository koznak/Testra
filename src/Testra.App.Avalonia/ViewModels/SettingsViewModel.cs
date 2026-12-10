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

    [ObservableProperty] private string _theme = "Dark";
    [ObservableProperty] private int _requestTimeoutSeconds = 30;
    [ObservableProperty] private bool _validateSsl = true;
    [ObservableProperty] private long _maxResponseBodyBytes = 2 * 1024 * 1024;
    [ObservableProperty] private bool _followRedirects = true;
    [ObservableProperty] private string _llmBaseUrl = string.Empty;
    [ObservableProperty] private string _llmModel = string.Empty;
    [ObservableProperty] private string _llmApiKey = string.Empty;
    [ObservableProperty] private string? _message;

    public async Task LoadAsync()
    {
        var result = await _mediator.SendAsync(new GetSettingsQuery());
        if (!result.Succeeded || result.Value is null)
        {
            Message = result.Error;
            return;
        }

        Theme = NormalizeTheme(result.Value.Theme);
        RequestTimeoutSeconds = result.Value.RequestTimeoutSeconds;
        ValidateSsl = result.Value.ValidateSsl;
        MaxResponseBodyBytes = result.Value.MaxResponseBodyBytes;
        FollowRedirects = result.Value.FollowRedirects;
        LlmBaseUrl = result.Value.LlmBaseUrl;
        LlmModel = result.Value.LlmModel;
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
            LlmApiKey));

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

    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        Message = "Testing the model…";
        var result = await _mediator.SendAsync(new TestLlmConnectionCommand(LlmBaseUrl, LlmModel, LlmApiKey));
        Message = result.Succeeded ? "The model responded." : result.Error;
    }

    partial void OnThemeChanged(string value) => ThemeService.Apply(NormalizeTheme(value));

    private static string NormalizeTheme(string? theme) =>
        ThemeService.IsLight(theme) ? "Light" : "Dark";
}
