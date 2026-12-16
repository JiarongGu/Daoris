using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Views;

public sealed record RoleSetting(string File, string Path, string? Value);

/// <summary>Explain the draft's resolved settings without preparing a session,
/// touching an account or probing a program on the person's machine.</summary>
public sealed record RolePreview(Cast Cast, IReadOnlyDictionary<string, RoleSetting> Origins,
    IEnumerable<string> Doors, IReadOnlyList<string> Asking, int AskSeconds, Words Harness, bool Pinned,
    IEnumerable<Words> Steps, IReadOnlyList<Cast> Next, IEnumerable<string> Queues,
    CompactionSettings? Compaction, Words? Missing)
{
    // Defaults such as the answer time have no file or key. Send the effective
    // values independently of the authored settings, as on a run or limit row.
    public static RolePreview From(Given given) =>
        new(given.Cast, Settings(given), given.Doors.Keys, given.Asking!, given.AskSeconds,
            Words.Status(given.Harness), given.Pinned, given.OnLimit.Select(Words.Status),
            given.Next, given.Queues.Keys, given.Compaction, Guidance(given));

    // Keep each launch value next to its winning file and key. In particular
    // an account can replace a role's environment entry, including its spelling.
    static IReadOnlyDictionary<string, RoleSetting> Settings(Given given)
    {
        var values = new Dictionary<string, string?>
        {
            ["cast.provider"] = given.Cast.Provider,
            ["cast.model"] = given.Cast.Model,
            ["cast.effort"] = given.Cast.Effort,
            ["cast.account"] = given.Cast.Account,
            ["askSeconds"] = given.AskSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        foreach (var (name, value) in given.Env) values[$"env.{name}"] = value;
        foreach (var (name, door) in given.Doors)
        {
            values[$"declared.doors.{name}"] = $"{door.Kind} · {JsonNamingPolicy.CamelCase.ConvertName(door.Is.ToString())}";
            values[$"doors.{name}"] = door.Cell == Cell.Refused ? "false" : JsonNamingPolicy.CamelCase.ConvertName(door.Cell.ToString());
        }
        foreach (var (name, kind) in given.Queues) values[$"declared.queues.{name}"] = kind;

        return given.Origins!.ToDictionary(pair => pair.Key,
            pair => new RoleSetting(pair.Value.File, pair.Value.Path, values.GetValueOrDefault(pair.Key)));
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
