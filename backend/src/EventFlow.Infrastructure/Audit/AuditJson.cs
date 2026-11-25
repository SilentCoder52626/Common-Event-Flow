using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace EventFlow.Infrastructure.Audit;

/// <summary>
/// Serializes audit snapshots, dropping any field whose name looks secret (FR-AUD-04) at every
/// nesting level. Callers should not pass such fields; this is the safety net if one slips in.
/// </summary>
public static class AuditJson
{
    private static readonly string[] SensitiveFragments =
        ["password", "token", "secret", "joinurl", "joininstructions", "passcode", "securitystamp", "hash"];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // readable non-ASCII text in the stored JSON
        Converters = { new JsonStringEnumConverter() },
    };

    public static string? Serialize(object? snapshot)
    {
        if (snapshot is null)
        {
            return null;
        }

        var node = JsonSerializer.SerializeToNode(snapshot, snapshot.GetType(), Options);
        Strip(node);
        return node?.ToJsonString(Options);
    }

    public static bool IsSensitive(string propertyName)
    {
        var normalized = propertyName.Replace("_", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        return SensitiveFragments.Any(f => normalized.Contains(f, StringComparison.Ordinal));
    }

    private static void Strip(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).Where(IsSensitive).ToList())
                {
                    obj.Remove(key);
                }
                foreach (var child in obj.Select(p => p.Value).ToList())
                {
                    Strip(child);
                }
                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Strip(item);
                }
                break;
        }
    }
}
