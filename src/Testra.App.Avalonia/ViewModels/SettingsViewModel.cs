using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.App.Avalonia.Services;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Features.Scenarios;
using Testra.Application.Features.Settings;

namespace Testra.App.Avalonia.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IMediator _mediator;

    private readonly ModelProfileStore _profiles;
    private readonly ModelEndpointPolicy _policy;
    private bool _profileLoadFailed;

    public SettingsViewModel(IMediator mediator, ModelProfileStore profiles, ModelEndpointPolicy policy)
    {
        _mediator = mediator;
        _profiles = profiles;
        _policy = policy;
    }

    [ObservableProperty] private ModelProfile[] _profilesList = [];
    [ObservableProperty] private ModelProfile? _selectedProfile;
    [ObservableProperty] private string _profileName = "";

    partial void OnLlmBaseUrlChanged(string value) => LlmApiKey = "";

    partial void OnSelectedProfileChanged(ModelProfile? value)
    {
        if (value is null) return;
        ProfileName = value.Name;
        LlmBaseUrl = value.Endpoint;
        LlmModel = value.Model;
        LlmStreaming = value.Stream;
        LlmTimeoutSeconds = value.TimeoutSeconds;
        LlmApiKey = value.ApiKey;
    }

    [RelayCommand]
    private void UseOllama()
    {
        SelectedProfile = null;
        ProfileName = "Ollama";
        LlmBaseUrl = "http://localhost:11434/v1";
        LlmApiKey = "";
        LlmModel = "";
        LlmStreaming = true;
    }

    [RelayCommand]
    private void StoreProfile()
    {
        var name = ProfileName.Trim();
        if (name.Length is 0 or > 64 || string.IsNullOrWhiteSpace(LlmModel) ||
            !_policy.Allows(LlmBaseUrl.Trim()) || LlmTimeoutSeconds is < 1 or > 600)
        {
            MessageIsError = true;
            Message = "Enter a profile name, allowed endpoint, model and valid timeout.";
            return;
        }
        var profile = new ModelProfile(name, LlmBaseUrl.Trim(), LlmModel.Trim(), LlmApiKey, LlmStreaming, LlmTimeoutSeconds);
        if (ProfilesList.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p != SelectedProfile))
        {
            MessageIsError = true;
            Message = "Select that profile to update it, or choose a different name.";
            return;
        }
        Persist([.. ProfilesList.Where(p => !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)), profile], profile);
    }

    [RelayCommand]
    private void RemoveProfile()
    {
        if (SelectedProfile is null) return;
        Persist(ProfilesList.Where(p => p != SelectedProfile).ToArray(), null);
    }

    private void Persist(ModelProfile[] updated, ModelProfile? selection)
    {
        try
        {
            if (_profileLoadFailed) throw new InvalidOperationException();
            _profiles.Save(updated);
            ProfilesList = updated;
            SelectedProfile = selection;
            MessageIsError = false;
            Message = selection == null ? "Profile removed. Active settings are unchanged." : "Profile stored. Save settings to activate.";
        }
        catch (Exception)
        {
            MessageIsError = true;
            Message = "Could not write local model profiles. Check storage and local protection.";
        }
    }

    public IReadOnlyList<string> AvailableThemes => ThemeService.AvailableThemes;

    public IReadOnlyList<string> StartupViews { get; } = ["Home", "Resume", "Scenario", "Request"];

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
        try { ProfilesList = _profiles.Read(); }
        catch (Exception)
        {
            _profileLoadFailed = true;
            MessageIsError = true;
            Message = "Saved model profiles could not be unlocked. Profile changes are disabled.";
        }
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
        if (!string.IsNullOrWhiteSpace(LlmBaseUrl) && !_policy.Allows(LlmBaseUrl.Trim()))
        {
            MessageIsError = true;
            Message = "The model endpoint is invalid or blocked by policy.";
            return;
        }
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
