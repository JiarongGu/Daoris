using System.Collections.Immutable;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

public sealed record StandingGrant(string Scope, string Role, string Door, Declaration Approved);
public sealed record SwitchFailure(string Session, string Reason, ImmutableArray<StandingGrant> Grants);

public sealed record DecidingRule(string Kind, string? Name, Origin? Source, long? Charter = null);
public sealed record PermissionDecision(string Kind, Cell Verdict, IReadOnlyList<DecidingRule> By, bool Restricted, bool Lacking);
public sealed record PermissionDoor(string Name, Declaration Declaration, Origin Source, Cell Cell, bool Constraint, PermissionDecision? Decision,
    string? Description, string? Input);

/// <summary>Read the same profile as the scoped rows. A tool publishes one concrete kind even if its
/// declaration is a glob. A class of native acts needs a sample request before it has a verdict.</summary>
public sealed record RolePermissions(string Role, string Companion, IReadOnlyList<PermissionDoor> Doors, PermissionDecision? Request)
{
    internal static RolePermissions Inspect(Services services, Profile profile, Place place, string role, string revision,
        string companion, List<SettingsFile> chain, string? request)
    {
        var judge = Plans.Judge(Given.Of(null, profile, revision), profile, role, place, services);
        var constraints = chain.SelectMany(f => f.Additions).Where(p => p.Value.Door.Is == DoorIs.Own).Select(p => p.Key).ToHashSet();
        var doors = profile.Doors.Select(p =>
        {
            var kind = p.Value.Is == DoorIs.Own ? p.Value.Kind : RuntimeProtocol.Act(p.Key);
            // A built-in declaration has no file, as the settings rows show every built-in.
            var source = profile.Origins.GetValueOrDefault($"declared.doors.{p.Key}") ?? new("", $"doors.{p.Key}");
            return new PermissionDoor(p.Key, p.Value.Permission, source, p.Value.Cell,
                constraints.Contains(p.Key), p.Value.Is == DoorIs.Own && Glob.Wild(kind) ? null : judge(kind),
                p.Value.Description, p.Value.Input?.GetRawText());
        });
        return new(role, companion, [.. doors], string.IsNullOrWhiteSpace(request) ? null : judge(request));
    }
}
