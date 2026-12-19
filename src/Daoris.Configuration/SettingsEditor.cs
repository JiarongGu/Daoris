using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Configuration;

/// <summary>The part of a scope file Settings can replace. Keep the original sources on disk,
/// including what outsideRules and plugin rules resolve against; the checkout (repositoryFolder) is a setting the person writes.</summary>
public static class SettingsEditor
{
    static readonly JsonDocumentOptions strict = new() { AllowDuplicateProperties = false };
    static readonly JsonSerializerOptions indented = new()
    {
        WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Format(JsonObject root) => root.ToJsonString(indented);

    static IEnumerable<(JsonObject Parent, string? Plugin, string Key)> Sources(JsonObject root)
    {
        // repositoryFolder is the person's to set (a registration); outsideRules stay read only, since they pull rules from outside Daoris's home.
        if (root.ContainsKey("outsideRules")) yield return (root, null, "outsideRules");
        if (root["plugins"] is JsonObject plugins)
            foreach (var (id, value) in plugins)
                if (value is JsonObject plugin && plugin.ContainsKey("rules")) yield return (plugin, id, "rules");
    }

    static string Path(string? plugin, string key) => plugin is null ? key : $"plugins.{plugin}.{key}";

    public static (string Text, SettingValue[] Excluded, bool RepairAtSource) Read(string file, string text)
    {
        if (text.Length == 0) return (text, [], false);
        try
        {
            if (JsonNode.Parse(text, documentOptions: strict) is not JsonObject root) return (text, [], false);
            var excluded = new List<SettingValue>();
            foreach (var (parent, plugin, key) in Sources(root))
            {
                excluded.Add(new(file, Path(plugin, key), parent[key]?.ToJsonString(indented)));
                parent.Remove(key);
            }
            return (excluded.Count == 0 ? text : Format(root), [.. excluded], false);
        }
        // Without an unambiguous object there is no way to separate editable and protected fields.
        catch (JsonException) { return ("", [], true); }
    }

    internal static string Restore(string file, string text, byte[]? disk)
    {
        var draft = JsonNode.Parse(text, documentOptions: strict) as JsonObject ?? throw new JsonException();
        foreach (var (_, plugin, key) in Sources(draft))
            throw new FormatException($"{file} · {Path(plugin, key)} is read only in Settings");
        if (disk is null || disk.Length == 0 || JsonNode.Parse(SettingsFile.Content(disk), documentOptions: strict) is not JsonObject root)
            return text;
        var restored = false;
        foreach (var (parent, plugin, key) in Sources(root))
        {
            var target = plugin is null ? draft : (draft["plugins"] as JsonObject)?[plugin] as JsonObject;
            if (target is null) throw new FormatException($"{file} · removing the plugin would remove {Path(plugin, key)}");
            target[key] = parent[key]?.DeepClone();
            restored = true;
        }
        return restored ? Format(draft) : text;
    }
}
