using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record RoleSetting(string File, string Path, string? Value);

/// <summary>Explain the draft's resolved settings without preparing a session,
/// touching an account or probing a program on the person's machine.</summary>
public sealed record RolePreview(Cast Cast, IReadOnlyDictionary<string, RoleSetting> Origins,
    IReadOnlyList<string> Asking, string Givens, Words? Missing)
{
    public static RolePreview From(Given given, Card? driver)
    {
        // Explain includes native classes. Only the declared doors here are
        // offered by the runtime and wait on a Daoris permission decision.
        var asking = given.Doors.Where(d => d.Value is { Is: not DoorIs.Own, Cell: Cell.Ask })
            .Select(d => d.Key).ToArray();
        var fields = JsonSerializer.Serialize(new
        {
            given.Harness, given.Doors, given.Queues, given.Pinned, given.OnLimit, given.Next, given.Compaction,
        }, Messages.Json);
        return new(given.Cast, Settings(given), asking, fields, Guidance(given, driver));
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
        };
        foreach (var (name, value) in given.Env) values[$"env.{name}"] = value;
        foreach (var (name, door) in given.Doors)
            values[$"doors.{name}"] = door.Cell == Cell.Refused ? "false" : JsonNamingPolicy.CamelCase.ConvertName(door.Cell.ToString());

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
