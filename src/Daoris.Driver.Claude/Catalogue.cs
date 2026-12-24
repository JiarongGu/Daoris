using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

/// <summary>The models of a sign-in as the program lists them (note 189). It says no by leaving a field out. So a row without one says no only where
/// another row of the same listing has it. An older program that never writes the field leaves every row open.</summary>
static class Catalogue
{
    /// <summary>The row for whatever the account runs by itself, and so the model of a role that names none. Its words describe that choice and not one model.</summary>
    internal const string Default = "default";

    // Permission modes are left out: every launch sets its own.
    static readonly (string Field, string Name)[] Abilities =
        [("supportsFastMode", "fast"), ("supportsAdaptiveThinking", "adaptiveThinking"), ("supportsThinkingOff", "thinkingOff")];

    /// <summary>None where the reply holds no listing.</summary>
    /// <param name="inForce">What the program would run by itself, the only default effort it tells.</param>
    /// <param name="summary">The opening window measured for this program's active model, if it answers.</param>
    public static IReadOnlyList<Model>? Read(JsonElement rows, Tier? inForce, JsonElement summary = default)
    {
        if (rows.ValueKind != JsonValueKind.Array) return null;
        JsonElement[] named = [.. rows.EnumerateArray().Where(row => row.Said("value") is not null)];
        if (named.Length == 0 && rows.GetArrayLength() > 0) return null;
        // A row that is off stands for a model this program is too old for.
        JsonElement[] listed = [.. named.Where(row => row.Field("disabled").ValueKind != JsonValueKind.True).DistinctBy(row => row.Name("value"))];
        var rates = listed.Any(row => row.Has("supportsEffort") || row.Has("supportedEffortLevels"));
        var describes = listed.Any(row => Abilities.Any(can => row.Has(can.Field)));

        var active = summary.Said("model");
        // maxTokens can be lowered by the program's own compaction setting.
        var capacity = summary.ReadCount("rawMaxTokens") is > 0 and <= int.MaxValue and var tokens ? (int?)tokens : null;
        Model Of(JsonElement row, string name)
        {
            var efforts = Efforts(row, rates);
            var observed = active is not null && Runs(row) == active && Window(name) == Window(active) ? capacity : null;
            return new(name, observed ?? Window(name) ?? Window(Runs(row)))
            {
                Efforts = efforts, DefaultEffort = inForce is { Model: { } model, Effort: { } effort } && Codec.Plain(model) == Codec.Plain(Runs(row))
                    && efforts?.Contains(effort) != false ? effort : null,
                Features = describes ? [.. Abilities.Where(can => row.Field(can.Field).ValueKind == JsonValueKind.True).Select(can => can.Name)] : null,
            };
        }

        List<Model> models = [.. listed.Select(row => Of(row, row.Name("value")) with
        {
            DisplayName = row.Said("displayName"), Description = row.Said("description"),
        })];
        // A run says the full name, and a role can hold on to it when the alias moves on. The words of its alias describe it too, unless one of the two
        // asks for another window.
        foreach (var row in listed.OrderBy(row => row.Name("value") == Default))
            if (Runs(row) is var runs && models.All(model => model.Name != runs))
                models.Add(row.Name("value") != Default && Window(runs) == Window(row.Name("value"))
                    ? Of(row, runs) with { DisplayName = row.Said("displayName"), Description = row.Said("description") } : Of(row, runs));
        return models;
    }

    static string Runs(JsonElement row) => row.Said("resolvedModel") ?? row.Name("value");

    // The listing gives no size. This mark in a name asks for the larger window.
    static int? Window(string name) => name.EndsWith("[1m]", StringComparison.Ordinal) ? 1_000_000 : null;

    static IReadOnlyList<string>? Efforts(JsonElement row, bool rates)
    {
        if (row.Field("supportsEffort").ValueKind == JsonValueKind.False) return [];
        if (!row.Has("supportsEffort") && !row.Has("supportedEffortLevels")) return rates ? [] : null;
        return row.Words("supportedEffortLevels") is { Count: > 0 } levels ? levels : null;
    }
}
