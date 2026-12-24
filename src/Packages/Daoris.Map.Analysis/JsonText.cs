using System.Text;
using System.Text.Json;

namespace Daoris.Map;

/// <summary>JSON as people write it by hand, with comments and trailing commas, and the lines its properties stand on.</summary>
static class JsonText
{
    public static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, AllowDuplicateProperties = false };

    public static JsonElement Root(JsonDocument document) =>
        document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement : throw new Unreadable("it is not a JSON object");

    // JsonDocument gives values but no locations. Follow property tokens at the
    // relevant depth, so comments, escapes and repeated values cannot move evidence.
    public static Dictionary<(string Section, string Name), Queue<int>> Lines(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var positions = new Dictionary<(string, string), Queue<int>>();
        var section = "";
        int line = 1, from = 0;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            var name = reader.GetString()!;
            var depth = reader.CurrentDepth;
            if (depth == 1) section = name;
            else if (depth != 2 && !(depth == 3 && name == "key")) continue;
            var at = (int)reader.TokenStartIndex;
            line += bytes.AsSpan(from, at - from).Count((byte)'\n');
            from = at;
            var key = (depth == 1 ? "" : section, name);
            if (!positions.TryGetValue(key, out var queue)) positions[key] = queue = new();
            queue.Enqueue(line);
        }
        return positions;
    }
}
