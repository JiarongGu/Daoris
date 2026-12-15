using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record RoleSetting(string File, string Path, string? Value);

/// <summary>Explain the draft's resolved settings without preparing a session,
/// touching an account or probing a program on the person's machine.</summary>
public sealed record RolePreview(Cast Cast, IReadOnlyDictionary<string, RoleSetting> Origins,
    IReadOnlyList<string> Asking, int AskSeconds, Words Harness, bool Pinned,
    IEnumerable<Words> Steps, IReadOnlyList<Cast> Next, IEnumerable<string> Queues,
    CompactionSettings? Compaction, Words? Missing)
{
    // Defaults such as the answer time have no file or key. Send the effective
    // values independently of the authored settings, as on a run or limit row.
    public static RolePreview From(Given given, Card? driver)
    {
        return new(given.Cast, Settings(given), Questions(given), given.AskSeconds,
            Words.Status(given.Harness), given.Pinned, given.OnLimit.Select(Words.Status),
            given.Next, given.Queues.Keys, given.Compaction, Guidance(given, driver));
    }

    static readonly Conditions Charter = new(Services.Charter.Rules);

    // Explain has every rule, including globs and own rules which can also
    // match an offered door. Judge the same kind as the session will publish.
    static string[] Questions(Given given)
    {
        if (given.Harness == Configuration.Harness.Restricted) return []; // Configuration refuses without showing a card.
        const string session = "preview";
        var attrs = given.ConsumerAttrs("agent", session).With("profile", given.ProfileHash);
        // Like the prepared session this consumer has a parent. A parentless
        // consumer would be a charter member in the kernel.
        var agent = new Consumer(1, 0, attrs, default);
        var rules = new Authority(Charter, new(Compiler.Compile(given)), _ => []);
        return [.. from door in given.OfferedDoors()
                   let request = new Request([agent], door.Value.Kind, session, Attrs.None, default)
                   where Gate.Decide(request, rules).Judged == Judged.Asked
                   select door.Key];
    }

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

    static Words? Guidance(Given given, Card? driver)
    {
        // A failed account selection has its own explanation in the reply.
        if (given.Refusal is not null) return null;
        if (string.IsNullOrWhiteSpace(given.Cast.Provider)) return new("views.needProvider");
        if (driver is null)
            return new("views.needDriver", new Dictionary<string, string> { ["provider"] = given.Cast.Provider });
        if (driver.Resolve(given.Cast.Model) is null) return new("views.needModel");

        // Match the driver's case-insensitive launch environment.
        bool Missing(string name)
        {
            var entry = given.Env.LastOrDefault(pair => name.Equals(pair.Key, StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrWhiteSpace(entry.Value);
        }
        var variables = driver.LaunchVariables.Where(Missing).ToArray();
        return variables.Length == 0 ? null : new("views.needEnvironment",
            new Dictionary<string, string> { ["variables"] = string.Join(", ", variables) });
    }
}
