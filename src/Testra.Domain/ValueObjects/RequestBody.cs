using Testra.Domain.Enums;

namespace Testra.Domain.ValueObjects;

public sealed record ResponseContract(string Status, string MediaType, string Schema);

public sealed class RequestBody
{
    public string? ProtectedPostmanTests { get; set; }

    public BodyMode Mode { get; set; } = BodyMode.None;

    public string RawContent { get; set; } = string.Empty;

    public string ContentType { get; set; } = "application/json";

    public List<KeyValuePairItem> FormUrlEncoded { get; set; } = [];

    public List<ResponseContract> ResponseContracts { get; set; } = [];

    public RequestBody Clone() => new()
    {
        ProtectedPostmanTests = ProtectedPostmanTests,
        Mode = Mode,
        ResponseContracts = [..ResponseContracts],
        RawContent = RawContent,
        ContentType = ContentType,
        FormUrlEncoded = FormUrlEncoded.Select(x => x.Clone()).ToList()
    };
}
