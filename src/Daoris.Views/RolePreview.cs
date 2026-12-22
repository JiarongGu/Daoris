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
        var plugins = given.Doors.Where(d => d.Value.Plugin is not null)
            .GroupBy(d => (d.Value.Plugin!.Id, File: Source(d.Key)))
            .Select(group => new InstalledPlugin(group.Key.Id, group.Key.File, group.Select(d => new PluginTool(
                d.Key, d.Value.Description!, d.Value.Input!.Value.GetRawText(),
                Words.Status(given.Effective!.GetValueOrDefault(d.Key, Cell.Refused))))));
        var rules = given.Doors.Select(d => new RoleRule(d.Value.Kind, Words.Status(d.Value.Cell), Source(d.Key, true)));
        return new(given.Cast, given.Settings(), given.Doors.Keys, given.Asking!, given.AskSeconds,
            Words.Status(given.Harness), given.Pinned, given.OnLimit.Select(Words.Status),
            given.Next, given.Queues.Keys, given.Compaction, Guidance(given), plugins, rules);
    }


    static Words? Guidance(Given given) => given.Launch switch
    {
        _ when given.Refusal is not null => null,
        _ when string.IsNullOrWhiteSpace(given.Cast.Provider) => new("views.needProvider"),
        null => new("views.needDriver", new Dictionary<string, string> { ["provider"] = given.Cast.Provider }),
        { HarnessSupported: false } => new("views.needFullHarness"),
        { ModelAvailable: false } => new("views.needModel"),
        { MissingVariables: { Length: > 0 } missing } => new("views.needEnvironment",
            new Dictionary<string, string> { ["variables"] = string.Join(", ", missing) }),
        _ => null,
    };
}
