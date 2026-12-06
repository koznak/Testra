using CommunityToolkit.Mvvm.ComponentModel;
using Testra.Domain.ValueObjects;

namespace Testra.App.Avalonia.ViewModels;

public partial class KeyValueRowViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.NewGuid();

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private string _key = string.Empty;

    [ObservableProperty]
    private string _value = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    public KeyValuePairItem ToModel() => new()
    {
        Id = Id == Guid.Empty ? Guid.NewGuid() : Id,
        Enabled = Enabled,
        Key = Key,
        Value = Value,
        Description = Description
    };

    public static KeyValueRowViewModel FromModel(KeyValuePairItem item) => new()
    {
        Id = item.Id,
        Enabled = item.Enabled,
        Key = item.Key,
        Value = item.Value,
        Description = item.Description
    };
}
