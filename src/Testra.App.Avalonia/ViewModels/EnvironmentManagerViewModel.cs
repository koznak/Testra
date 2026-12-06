using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.DTOs;
using Testra.Application.Features.Environments;

namespace Testra.App.Avalonia.ViewModels;

public partial class EnvironmentManagerViewModel : ObservableObject
{
    private readonly IMediator _mediator;

    public EnvironmentManagerViewModel(IMediator mediator)
    {
        _mediator = mediator;
    }

    public ObservableCollection<EnvironmentDto> Environments { get; } = [];
    public ObservableCollection<VariableRowViewModel> Variables { get; } = [];

    [ObservableProperty] private Guid _workspaceId;
    [ObservableProperty] private EnvironmentDto? _selectedEnvironment;
    [ObservableProperty] private string _environmentName = string.Empty;
    [ObservableProperty] private string? _message;

    public async Task LoadAsync(Guid workspaceId)
    {
        WorkspaceId = workspaceId;
        var result = await _mediator.SendAsync(new GetEnvironmentsQuery(workspaceId));
        Environments.Clear();
        if (result.Succeeded && result.Value is not null)
        {
            foreach (var env in result.Value)
            {
                Environments.Add(env);
            }
        }

        SelectedEnvironment = Environments.FirstOrDefault();
    }

    partial void OnSelectedEnvironmentChanged(EnvironmentDto? value)
    {
        EnvironmentName = value?.Name ?? string.Empty;
        Variables.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var variable in value.Variables)
        {
            Variables.Add(new VariableRowViewModel
            {
                Id = variable.Id,
                Key = variable.Key,
                Value = variable.Value,
                IsEnabled = variable.IsEnabled,
                IsSecret = variable.IsSecret
            });
        }

        if (Variables.Count == 0)
        {
            Variables.Add(new VariableRowViewModel());
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var result = await _mediator.SendAsync(new CreateEnvironmentCommand(WorkspaceId, "New Environment"));
        if (result.Succeeded)
        {
            await LoadAsync(WorkspaceId);
            SelectedEnvironment = Environments.LastOrDefault();
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedEnvironment is null)
        {
            return;
        }

        var result = await _mediator.SendAsync(new SaveEnvironmentCommand(
            SelectedEnvironment.Id,
            EnvironmentName,
            Variables.Where(v => !string.IsNullOrWhiteSpace(v.Key))
                .Select(v => new VariableDto(v.Id, v.Key, v.Value, v.IsEnabled, v.IsSecret))
                .ToList()));

        Message = result.Succeeded ? "Environment saved" : result.Error;
        if (result.Succeeded)
        {
            await LoadAsync(WorkspaceId);
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedEnvironment is null)
        {
            return;
        }

        var result = await _mediator.SendAsync(new DeleteEnvironmentCommand(SelectedEnvironment.Id));
        if (result.Succeeded)
        {
            await LoadAsync(WorkspaceId);
        }
    }

    [RelayCommand]
    private void AddVariable() => Variables.Add(new VariableRowViewModel());
}

public partial class VariableRowViewModel : ObservableObject
{
    [ObservableProperty] private Guid _id = Guid.NewGuid();
    [ObservableProperty] private string _key = string.Empty;
    [ObservableProperty] private string _value = string.Empty;
    [ObservableProperty] private bool _isEnabled = true;
    [ObservableProperty] private bool _isSecret;
}
