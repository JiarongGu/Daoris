using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>What a session says can be chosen in it, read alike by a check of an account and by a run. The efforts a session lists are those of the model
/// it is on, and nothing here gives them to another model.</summary>
public static class AcpOptions
{
    /// <summary>An option is known by its category, which a program may leave out, or else by its id.</summary>
    internal static readonly string[] Modes = ["mode"], Models = ["model"], Efforts = ["thought_level", "reasoning_effort", "effort"];

    internal static JsonElement[] Items(JsonElement list) => list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : [];

    // An on and off switch has no value to choose. A program can offer one for thinking beside its levels, and then the longer menu is the effort.
    internal static JsonElement? Find(JsonElement options, string[] names)
    {
        var selects = Items(options).Where(o => o.Field("currentValue").ValueKind == JsonValueKind.String).Select(o => (JsonElement?)o).ToArray();
        JsonElement? By(string field) => selects.Where(o => names.Contains(o!.Value.Said(field))).MaxBy(o => Values(o).Length);
        return By("category") ?? By("id");
    }

    // A select's options are values or groups of them.
    static IEnumerable<(string Value, JsonElement Row, string? Group)> Choices(JsonElement option) => Items(option.Field("options"))
        .SelectMany(o => o.Has("options") ? Items(o.Field("options")).Select(row => (Row: row, Group: o.Said("name"))) : [(o, null)])
        .Where(c => c.Row.Said("value") is not null).Select(c => (c.Row.Said("value")!, c.Row, c.Group)).DistinctBy(c => c.Item1);

    internal static string[] Values(JsonElement? option) => option is { } select ? [.. Choices(select).Select(c => c.Value)] : [];

    /// <summary>The models of a list that stands beside the options, as older programs have it, each with what the program says of it there.</summary>
    public static Model[] Listed(JsonElement state, AcpDialect dialect) =>
        [.. Items(state.Field("availableModels")).Select(dialect.Listed).OfType<Model>().DistinctBy(m => m.Name)];

    /// <summary>The models a new session offers, none where it offers no choice.</summary>
    /// <param name="only">The one model of a program that offers no choice.</param>
    internal static Model[]? Catalog(JsonElement session, AcpDialect dialect, Model? only = null)
    {
        var (options, state) = (session.Field("configOptions"), session.Field("models"));
        var listed = Listed(state, dialect);
        if (Find(options, Models) is { } choice) return At(choice.Said("currentValue"), Offered(choice, listed));
        return listed.Length > 0 ? At(state.Said("currentModelId"), listed) : only is null ? null : At(only.Name, [only]);

        Model[] At(string? current, Model[] models) => [.. models.Select(m => m.Name == current ? Running(m, options) : m)];
    }

    static Model[] Offered(JsonElement option, Model[] listed)
    {
        var known = listed.ToDictionary(m => m.Name);
        var rows = Choices(option).Select(c => (c.Value, Name: c.Row.Said("name"), About: c.Row.Said("description"), c.Group)).ToArray();
        // Two groups can each have a model of one name.
        var shared = rows.Where(r => r.Name is not null).CountBy(r => r.Name!).Where(n => n.Value > 1).Select(n => n.Key).ToHashSet();
        return [.. rows.Select(r =>
        {
            var model = known.GetValueOrDefault(r.Value) ?? new Model(r.Value, null);
            var name = r is { Name: { } said, Group: { } group } && shared.Contains(said) ? $"{said} ({group})" : r.Name;
            return model with { DisplayName = name ?? model.DisplayName, Description = r.About ?? model.Description };
        })];
    }

    /// <summary>The model with the efforts of a session that is on it now. One with options and none for the effort has none to set. One without
    /// options leaves it open.</summary>
    internal static Model Running(Model model, JsonElement options) => options.ValueKind != JsonValueKind.Array ? model
        : Find(options, Efforts) is { } effort ? model with { Efforts = Values(effort), DefaultEffort = effort.Said("currentValue") }
        : model with { Efforts = [], DefaultEffort = null };
}
