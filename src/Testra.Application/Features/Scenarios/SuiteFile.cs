using System.Text.Json;
using Testra.Application.Common;

namespace Testra.Application.Features.Scenarios;

public sealed record SuiteEntry(string Path, IReadOnlyList<string> Tags);

public static class SuiteFile
{
    public static Result<IReadOnlyList<SuiteEntry>> Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out var value) || value != 1 ||
                !root.TryGetProperty("scenarios", out var list) || list.ValueKind != JsonValueKind.Array ||
                list.GetArrayLength() == 0)
                return Result.Failure<IReadOnlyList<SuiteEntry>>("Expected a version 1 suite with at least one scenario.");

            var entries = new List<SuiteEntry>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("path", out var path) || path.ValueKind != JsonValueKind.String ||
                    path.GetString() is not { Length: > 0 } file || string.IsNullOrWhiteSpace(file) ||
                    System.IO.Path.IsPathRooted(file))
                    return Result.Failure<IReadOnlyList<SuiteEntry>>("Each suite entry needs a relative scenario path.");

                var tags = new List<string>();
                if (item.TryGetProperty("tags", out var tagList))
                {
                    if (tagList.ValueKind != JsonValueKind.Array)
                        return Result.Failure<IReadOnlyList<SuiteEntry>>("Suite entry tags must be an array.");
                    foreach (var tag in tagList.EnumerateArray())
                    {
                        if (tag.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(tag.GetString()))
                            return Result.Failure<IReadOnlyList<SuiteEntry>>("Suite tags must be nonempty strings.");
                        tags.Add(tag.GetString()!.Trim());
                    }
                }
                entries.Add(new SuiteEntry(file, tags));
            }

            return Result.Success<IReadOnlyList<SuiteEntry>>(entries);
        }
        catch (JsonException)
        {
            return Result.Failure<IReadOnlyList<SuiteEntry>>("The suite manifest is not valid JSON.");
        }
    }
}
