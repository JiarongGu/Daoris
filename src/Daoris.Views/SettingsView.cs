using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;

namespace Daoris.Views;

public sealed record SettingRow(string Key, IReadOnlyList<string>? Path, SettingValue Effective,
    IReadOnlyList<SettingDeclaration> Contributions, bool Modified, bool Additive, string? Json, IReadOnlyList<string>? Choices);

public sealed record SettingsView(ScopeChoice Selected, string? Workspace, IReadOnlyList<ScopeGroup> Scopes,
    IReadOnlyList<string> Workspaces, string Text, string Hash, string ActiveHash,
    IReadOnlyDictionary<string, string> Problems, GeneralSettings General, IReadOnlyList<RoleCast> Casts, string Revision,
    RolePermissions? Permissions, IReadOnlyList<SettingRow> Rows)
{
    public IReadOnlyList<SettingValue> Excluded { get; init; } = [];
    public bool RepairAtSource { get; init; }

    // Assemble the whole replacement from the draft's own base, never the
    // latest read. Avoid rounding numbers in untouched schemas in JavaScript.
    public static string Replacement(PressRequest press)
    {
        var text = press.Field("text");
        if (press.Field("kind") == "cast")
        {
            var edit = JsonSerializer.Deserialize<RoleCast>(text ?? "", Messages.Json);
            if (edit?.Cast is null || edit.Next is null) throw new JsonException();
            text = edit.Replacement();
        }
        if (press.Value("path") is not { } path) return text ?? throw new JsonException();
        if (path.Deserialize<string[]>() is not { Length: > 0 } keys || keys.Any(k => k is null)
            || press.Field("source") is not { } source) throw new JsonException();
        var strict = new JsonDocumentOptions { AllowDuplicateProperties = false };
        var root = JsonNode.Parse(source, documentOptions: strict) as JsonObject ?? throw new JsonException();
        var node = root;
        foreach (var key in keys[..^1])
        {
            if (!node.ContainsKey(key)) node[key] = new JsonObject();
            node = node[key] as JsonObject ?? throw new JsonException();
        }
        if (press.Value("reset") is { ValueKind: JsonValueKind.True }) node.Remove(keys[^1]);
        else
        {
            var value = JsonNode.Parse(text ?? throw new JsonException(), documentOptions: strict);
            if (press.Field("kind") == "declaration" && value is JsonObject door &&
                door["input"] is JsonValue schema && schema.TryGetValue<string>(out var input))
                door["input"] = JsonNode.Parse(input, documentOptions: strict);
            node[keys[^1]] = value;
        }
        return SettingsEditor.Format(root);
    }

    public static SettingsView Read(string body)
    {
        var read = ScopeReading.FromBody(body);
        var editable = SettingsEditor.Read(read.Selected.File, read.Text);
        return new(read.Selected, read.Workspace, read.Scopes, read.Workspaces, editable.Text, read.Hash, read.ActiveHash,
            read.Problems, read.General, read.Casts, read.Revision, read.Permissions, [.. read.Settings.Select(s => new SettingRow(s.Key, s.Path, s.Effective,
                [.. s.Declarations.Where(d => d.Effect != Contribution.Sets)], s.Modified, s.Additive, s.Json, s.Choices))])
            { Excluded = editable.Excluded, RepairAtSource = editable.RepairAtSource };
    }
}
