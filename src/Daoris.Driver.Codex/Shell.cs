using System.Globalization;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Driver;

namespace Daoris.Driver.Codex;

/// <summary>Git's settings in the shells Codex starts. Daoris starts Codex with some of them in its variables, and Codex hands on every variable unless a
/// person's `shell_environment_policy` says otherwise. One that leaves out names with KEY in them takes the names of the settings and leaves their count,
/// and Git then refuses every repository. The settings are said again in the policy's `set`, which Codex puts in after what it left out.</summary>
static class Shell
{
    const string Policy = "shell_environment_policy", Count = "GIT_CONFIG_COUNT", Safe = "safe.directory";

    // The thread overlays the account's policy one table at a time.
    static JsonObject? Of(JsonElement config, JsonObject given)
    {
        var policy = new JsonObject();
        foreach (var held in new[] { config.Field("config").Field(Policy), JsonSerializer.SerializeToElement(given[Policy]) }.Where(h => h.ValueKind == JsonValueKind.Object))
            foreach (var field in held.EnumerateObject().Where(f => f.Value.ValueKind != JsonValueKind.Null))
                if (field.Value.ValueKind == JsonValueKind.Object && policy[field.Name] is JsonObject table)
                    foreach (var row in field.Value.EnumerateObject()) table[row.Name] = JsonNode.Parse(row.Value.GetRawText());
                else policy[field.Name] = JsonNode.Parse(field.Value.GetRawText());
        var without = (policy["exclude"] as JsonArray ?? []).Select(pattern => pattern?.ToString())
            .Concat((policy["filters"] as JsonObject ?? []).Where(filter => filter.Value?.ToString() == "exclude").Select(filter => filter.Key));
        return policy.Count == 0 || without.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, Count)) ? null : policy;
    }

    internal static void Configure(JsonElement config, JsonObject given, IReadOnlyDictionary<string, string> variables)
    {
        if (!int.TryParse(variables.GetValueOrDefault(Count), NumberStyles.None, CultureInfo.InvariantCulture, out var length)
            || length == 0 || Of(config, given) is not { } policy) return;

        // A shell with its own Git settings keeps those. Only the working directories follow them.
        var own = policy["set"]?[Count];
        var at = 0;
        if (own is not null && !int.TryParse(own.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out at)) return;
        var entries = new List<(string Key, string Value)>();
        for (var i = 0; i < length; i++)
        {
            if (!variables.TryGetValue($"GIT_CONFIG_KEY_{i}", out var key) || !variables.TryGetValue($"GIT_CONFIG_VALUE_{i}", out var value)) return;
            if (own is null || key.Equals(Safe, StringComparison.OrdinalIgnoreCase)) entries.Add((key, value));
        }
        if (entries.Count == 0) return;
        if (given[Policy] is not JsonObject said) given[Policy] = said = [];
        if (said["set"] is not JsonObject set) said["set"] = set = [];
        foreach (var (key, value) in entries)
        {
            set[$"GIT_CONFIG_KEY_{at}"] = key;
            set[$"GIT_CONFIG_VALUE_{at}"] = value;
            at++;
        }
        set[Count] = at.ToString(CultureInfo.InvariantCulture);
    }
}
