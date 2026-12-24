using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

/// <summary>The models of a sign-in as Codex lists them, and what a run of its home makes of each (note 189). The listing leaves out the window. Codex keeps
/// the reply it was made from in the account's home, and works out a run's window from there.</summary>
static class Catalogue
{
    static readonly string[] Inputs = ["text", "image", "audio", "video", "file"];

    public static IEnumerable<Model> Read(JsonElement rows)
    {
        foreach (var row in rows.EnumerateArray())
        {
            if (row.Field("hidden").ValueKind == JsonValueKind.True || row.Said("model", "id") is not { } name) continue;
            var efforts = Each(row, "supportedReasoningEfforts", "reasoningEffort");
            yield return new(name, null)
            {
                DisplayName = row.Said("displayName"), Description = row.Said("description"), Efforts = efforts,
                // Codex writes `none` for a model without a default of its own.
                DefaultEffort = row.Said("defaultReasoningEffort") is { } level && efforts?.Contains(level) != false ? level : null,
                Inputs = row.Words("inputModalities")?.Intersect(Inputs).ToArray(), Features = Speeds(row),
            };
        }
    }

    /// <summary>The file Codex keeps the maker's list in.</summary>
    public static string KeptIn(string home, bool windows) => home + (windows ? '\\' : '/') + "models_cache.json";

    /// <summary>The home's own settings come before what a model does by itself. Whatever cannot be read leaves the listing as it was.</summary>
    public static List<Model> InForce(List<Model> models, JsonElement config, JsonElement kept)
    {
        if (config.ValueKind != JsonValueKind.Object) return models;
        // With a list of the person's own, the file is of another one.
        var rows = config.Has("model_catalog_json") ? default : Open(kept).Field("models");
        var chosen = config.Said("model_reasoning_effort");
        var byName = rows.ValueKind == JsonValueKind.Array
            ? rows.EnumerateArray().ToLookup(row => row.Said("slug")) : null;
        var requested = config.ReadCount("model_context_window");
        return [.. models.Select(model =>
        {
            var row = byName?[model.Name].FirstOrDefault(row => Describes(row, model)) ?? default;
            return model with
            {
                Window = Window(row, requested),
                MaxWindow = row.ReadCount("max_context_window") is > 0 and <= int.MaxValue and var max ? (int)max : null,
                // The listing does not say what comes of a level the model lacks.
                DefaultEffort = chosen is null ? model.DefaultEffort : model.Efforts?.Contains(chosen) == true ? chosen : null,
            };
        })];
    }

    static JsonElement Open(JsonElement reply)
    {
        if (reply.Said("dataBase64") is not { } data) return default;
        try { return JsonElement.Parse(Convert.FromBase64String(data)); }
        catch (Exception e) when (e is FormatException or JsonException) { return default; }
    }

    // The file can be of an earlier sign-in or an earlier day. It speaks for a model only where it says the same of it as the listing just did.
    static bool Describes(JsonElement row, Model model) => row.Said("default_reasoning_level") == model.DefaultEffort
        && model.Efforts is { } efforts && Each(row, "supported_reasoning_levels", "effort") is { } levels && levels.SequenceEqual(efforts);

    /// <summary>As Codex reckons it for a run (`usable_context_window` and `with_config_overrides` in its source): the size chosen in the home, at most the
    /// largest the model takes, less the share it keeps free.</summary>
    static int? Window(JsonElement row, long? chosen)
    {
        var largest = row.ReadCount("max_context_window");
        var size = chosen is { } asked ? Math.Min(asked, largest ?? asked) : row.ReadCount("context_window") ?? largest;
        return size * row.ReadCount("effective_context_window_percent") / 100 is > 0 and <= int.MaxValue and var window ? (int)window : null;
    }

    // Earlier servers name the speeds in one list, later ones describe them in another.
    static string[]? Speeds(JsonElement row)
    {
        var (names, tiers) = (row.Words("additionalSpeedTiers"), Each(row, "serviceTiers", "name"));
        return names is null && tiers is null ? null : [.. (names ?? []).Concat((tiers ?? []).Select(tier => tier.ToLowerInvariant())).Distinct()];
    }

    /// <summary>One field of every row. None where the list or any row lacks it.</summary>
    static string[]? Each(JsonElement value, string list, string field)
    {
        if (value.Field(list) is not { ValueKind: JsonValueKind.Array } rows) return null;
        string[] words = [.. rows.EnumerateArray().Select(row => row.Said(field) ?? "")];
        return words.Contains("") ? null : words;
    }
}
