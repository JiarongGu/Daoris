using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Configuration;

/// <summary>The part of a scope file Settings can replace. Keep outsideRules on disk: they pull rules from outside the home.
/// Settings can edit repositoryFolder after registration.</summary>
public static class SettingsEditor
{
    static readonly JsonDocumentOptions strict = new() { AllowDuplicateProperties = false };
    static readonly JsonSerializerOptions indented = new()
    {
        WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Format(JsonObject root) => root.ToJsonString(indented);

    const string Protected = "outsideRules";

    public static (string Text, SettingValue[] Excluded, bool RepairAtSource) Read(string file, string text)
    {
        if (text.Length == 0) return (text, [], false);
        try
        {
            if (JsonNode.Parse(text, documentOptions: strict) is not JsonObject root) return (text, [], false);
            if (!root.TryGetPropertyValue(Protected, out var value)) return (text, [], false);
            root.Remove(Protected);
            return (Format(root), [new(file, Protected, value?.ToJsonString(indented))], false);
        }
        // Without an unambiguous object there is no way to separate editable and protected fields.
        catch (JsonException) { return ("", [], true); }
    }

    internal static string Restore(string file, string text, byte[]? disk)
    {
        var draft = JsonNode.Parse(text, documentOptions: strict) as JsonObject ?? throw new JsonException();
        if (draft.ContainsKey(Protected)) throw new FormatException($"{file} · {Protected} is read only in Settings");
        if (disk is null || disk.Length == 0 || JsonNode.Parse(SettingsFile.Content(disk), documentOptions: strict) is not JsonObject root
            || !root.TryGetPropertyValue(Protected, out var value))
            return text;
        draft[Protected] = value?.DeepClone();
        return Format(draft);
    }
}
