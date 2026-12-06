namespace Testra.Domain.ValueObjects;

public sealed class KeyValuePairItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public KeyValuePairItem Clone() => new()
    {
        Id = Guid.NewGuid(),
        Key = Key,
        Value = Value,
        Description = Description,
        Enabled = Enabled
    };
}
