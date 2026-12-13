using System.Text.Json;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;

namespace Testra.App.Avalonia.Services;

public sealed record ModelProfile(string Name, string Endpoint, string Model, string ApiKey, bool Stream, int TimeoutSeconds)
{
    public override string ToString() => Name;
}

// Only opened from Settings. Keep inactive credentials out of the workspace settings DTO.
public sealed class ModelProfileStore(IAppDataPathProvider paths, ISecretProtector secrets)
{
    private string FilePath => Path.Combine(paths.GetRootPath(), "model-profiles-v1.protected");

    public ModelProfile[] Read()
    {
        try
        {
            var protectedText = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<ModelProfile[]>(secrets.Unprotect(protectedText))
                ?? throw new InvalidDataException("Unreadable profiles.");
        }
        catch (FileNotFoundException) { return []; }
    }

    public void Save(ModelProfile[] profiles)
    {
        var file = FilePath;
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, secrets.Protect(JsonSerializer.Serialize(profiles)));
            File.Move(temp, file, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
