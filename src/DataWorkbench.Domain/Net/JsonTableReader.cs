using System.Text.Json;

namespace DataWorkbench.Domain.Net;

/// <summary>
/// Flattens a REST API's JSON into a table so it can feed the same ingestion pipeline as a
/// file. Accepts an array of objects, a single object (one row), or an object wrapping an
/// array of objects (the first array property). Headers are the union of keys in first-seen
/// order; every value is rendered to text, so type inference happens downstream exactly as it
/// does for CSV. Nested objects and arrays are kept as their raw JSON text.
/// </summary>
public static class JsonTableReader
{
    public static (IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows) Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var array = ResolveArray(root);
        if (array is null)
        {
            if (root.ValueKind == JsonValueKind.Object)
            {
                var headers = root.EnumerateObject().Select(p => p.Name).ToList();
                var row = headers.Select(h => Stringify(root.GetProperty(h))).ToList();
                return (headers, new List<IReadOnlyList<string?>> { row });
            }

            throw new FormatException("Expected a JSON array of objects or an object.");
        }

        return ReadArray(array.Value);
    }

    private static JsonElement? ResolveArray(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root;
        }

        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Array)
                {
                    return property.Value;
                }
            }
        }

        return null;
    }

    private static (IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string?>>) ReadArray(JsonElement array)
    {
        var headers = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var objects = new List<JsonElement>();

        foreach (var element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("Expected an array of objects.");
            }

            objects.Add(element);
            foreach (var property in element.EnumerateObject())
            {
                if (seen.Add(property.Name))
                {
                    headers.Add(property.Name);
                }
            }
        }

        var rows = new List<IReadOnlyList<string?>>(objects.Count);
        foreach (var element in objects)
        {
            var row = new string?[headers.Count];
            for (var i = 0; i < headers.Count; i++)
            {
                row[i] = element.TryGetProperty(headers[i], out var value) ? Stringify(value) : null;
            }

            rows.Add(row);
        }

        return (headers, rows);
    }

    private static string? Stringify(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => element.GetRawText(),
    };
}
