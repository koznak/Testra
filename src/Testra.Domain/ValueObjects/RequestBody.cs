using Testra.Domain.Enums;

namespace Testra.Domain.ValueObjects;

public sealed class RequestBody
{
    public BodyMode Mode { get; set; } = BodyMode.None;

    public string RawContent { get; set; } = string.Empty;

    public string ContentType { get; set; } = "application/json";

    public List<KeyValuePairItem> FormUrlEncoded { get; set; } = [];

    public RequestBody Clone() => new()
    {
        Mode = Mode,
        RawContent = RawContent,
        ContentType = ContentType,
        FormUrlEncoded = FormUrlEncoded.Select(x => x.Clone()).ToList()
    };
}
