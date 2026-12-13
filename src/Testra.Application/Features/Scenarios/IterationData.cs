using System.Text.Json;
using Microsoft.VisualBasic.FileIO;
using Testra.Domain.Entities;

namespace Testra.Application.Features.Scenarios;

public static class IterationData
{
    public static List<Variable[]> Read(string text, bool csv)
    {
        var rows = new List<Variable[]>();
        if (csv)
        {
            using var parser = new TextFieldParser(new StringReader(text)) { TrimWhiteSpace = false };
            parser.SetDelimiters(",");
            var keys = parser.ReadFields() ?? [];
            while (!parser.EndOfData)
            {
                var values = parser.ReadFields() ?? [];
                if (values.Length != keys.Length) throw new InvalidDataException("CSV row width differs from header.");
                rows.Add(keys.Select((key, index) => Create(key, values[index])).ToArray());
            }
        }
        else
        {
            using var document = JsonDocument.Parse(text);
            foreach (var row in document.RootElement.EnumerateArray())
                rows.Add(row.EnumerateObject().Select(p => Create(p.Name, p.Value.ValueKind == JsonValueKind.String
                    ? p.Value.GetString()! : p.Value.GetRawText())).ToArray());
        }
        if (rows.Count == 0 || rows.Any(row => row.Length == 0 || row.Any(v => string.IsNullOrWhiteSpace(v.Key))
            || row.Select(v => v.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != row.Length))
            throw new InvalidDataException("Provide data rows with non-empty, unique column names.");
        return rows;
    }

    private static Variable Create(string key, string value) => new() { Key = key, Value = value, IsSecret = true };
}
