using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

public sealed record PluginTool(string Name, string Description, string Schema, Words Permission);
public sealed record InstalledPlugin(string Name, string Source, IEnumerable<PluginTool> Tools);
public sealed record RoleRule(string Kind, Words Permission, string Source);

/// <summary>Explain the draft's resolved settings without preparing a session,
/// touching an account or probing a program on the person's machine.</summary>
public sealed record RolePreview(Cast Cast, IReadOnlyDictionary<string, SettingValue> Origins,
    IEnumerable<string> Doors, IReadOnlyList<string> Asking, int AskSeconds, Words Harness, bool Pinned,
    IEnumerable<Words> Steps, IReadOnlyList<Cast> Next, IEnumerable<string> Queues,
    CompactionSettings? Compaction, Words? Missing, IEnumerable<InstalledPlugin> Plugins, IEnumerable<RoleRule> Rules)
{
    // Defaults such as the answer time have no file or key. Send the effective
    // values independently of the authored settings, as on a run or limit row.
    public static RolePreview From(Given given)
    {
        string Source(string name, bool rule = false) =>
            (rule ? given.Origins!.GetValueOrDefault($"doors.{name}") : null)?.File ??
            given.Origins!.GetValueOrDefault($"declared.doors.{name}")?.File ?? "";
        // A plugin's door is named plugin.<id>.<tool>, and an id holds no dot.
        var plugins = given.Doors.Where(d => d.Value.Is == DoorIs.Plugin)
            .GroupBy(d => (Id: d.Key.Split('.')[1], File: Source(d.Key)))
            .Select(group => new InstalledPlugin(group.Key.Id, group.Key.File, group.Select(d => new PluginTool(
                d.Key, d.Value.Description ?? "", d.Value.Input?.GetRawText() ?? "{}",
                Words.Status(given.Effective!.GetValueOrDefault(d.Key, Cell.Refused))))));
        var rules = given.Doors.Select(d => new RoleRule(d.Value.Kind, Words.Status(d.Value.Cell), Source(d.Key, true)));
        return new(given.Cast, given.Settings(), given.Doors.Where(d => d.Value.Cell != Cell.Refused).Select(d => d.Key), given.Asking!, given.AskSeconds,
            Words.Status(given.Harness), given.Pinned, given.OnLimit.Select(Words.Status),
            given.Next, given.Queues.Keys, given.Compaction, Guidance(given), plugins, rules);
    }

    /// <summary>What the first cast still needs. The rest are only tried where it cannot go on.</summary>
    static Words? Guidance(Given given)
    {
        if (given.Launch is not { IsDefaultOrEmpty: false } casts) return null;
        return casts[0] switch
        {
            // A restricted role refuses every class. Any other names the one rule its driver cannot keep.
            { Unfit: { Obstacle: Obstacle.Refuse } } when given.Harness == Runtime.Protocol.Harness.Restricted => new("views.needFullHarness"),
            { Unfit: { } unfit } => Words.Needs(unfit),
            { MissingVariables: { Length: > 0 } missing } when given.Refusal is null =>
                new("views.needEnvironment", new Dictionary<string, string> { ["variables"] = string.Join(", ", missing) }),
            _ => null,
        };
    }
}
