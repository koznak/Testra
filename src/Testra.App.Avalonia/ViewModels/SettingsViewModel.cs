using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Features.Settings;

namespace Testra.App.Avalonia.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IMediator _mediator;

    public SettingsViewModel(IMediator mediator)
    {
        _mediator = mediator;
    }

    [ObservableProperty] private string _theme = "Dark";
    [ObservableProperty] private int _requestTimeoutSeconds = 30;
    [ObservableProperty] private bool _validateSsl = true;
    [ObservableProperty] private long _maxResponseBodyBytes = 10 * 1024 * 1024;
    [ObservableProperty] private bool _followRedirects = true;
    [ObservableProperty] private string? _message;

    public async Task LoadAsync()
    {
        var result = await _mediator.SendAsync(new GetSettingsQuery());
        if (!result.Succeeded || result.Value is null)
        {
            Message = result.Error;
            return;
        }

        Theme = result.Value.Theme;
        RequestTimeoutSeconds = result.Value.RequestTimeoutSeconds;
        ValidateSsl = result.Value.ValidateSsl;
        MaxResponseBodyBytes = result.Value.MaxResponseBodyBytes;
        FollowRedirects = result.Value.FollowRedirects;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var result = await _mediator.SendAsync(new SaveSettingsCommand(
            Theme,
            RequestTimeoutSeconds,
            ValidateSsl,
            MaxResponseBodyBytes,
            FollowRedirects));

        Message = result.Succeeded ? "Settings saved" : result.Error;
    }
}
