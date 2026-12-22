using System.Text.Json.Nodes;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>The starter roles (note 56 G, D39 point 3): a lead, a builder and a reviewer for project work, and a writer and a reader for plain work (note 49), each a template of instructions and the doors it needs, and the
/// template whose work it checks, if any; none names a maker. A template is never read as a setting. It is copied once into the person's machine file, its cast written from the accounts signed in
/// then, and from then on the role is the person's: a new build changes none. The doors every role holds by build, `hand_back` and `status`, are not a
/// template.</summary>
static class Starters
{
    static readonly JsonObject Templates = Embedded("Starters.json")["roles"]!.AsObject(), WorkDoors = Embedded("WorkDoors.json")["doors"]!.AsObject();
    static readonly JsonObject RecordDoors = Embedded("RecordDoors.json")["doors"]!.AsObject();

    static JsonNode Embedded(string name)
    {
        using var stream = typeof(Starters).Assembly.GetManifestResourceStream($"Daoris.Configuration.{name}")!;
        return JsonNode.Parse(stream)!;
    }

    /// <summary>What a task at the place needs: no settings file there declares a role, a grants file's approvals being no declaration, and none is refused.</summary>
    public static bool Needed(IReadOnlyList<SettingsFile> files, Place place) =>
        place.Chain(files).All(f => f.Refusal is null && (f.Grants || f.Roles.Count == 0));

    /// <summary>The machine file's text with the templates copied into it, and the names copied; no text where no account is ready (the templates then left out, named as unfilled), and none where the file is not there to
    /// write into or already declares roles. A maker the person chose whose driver has no sign-in is ready with no account. The ready accounts are ranked in the person's order: their default cast, its alternatives, then the rest, makers by name and each one's accounts in file order. A template
    /// is cast on the first; one that checks another template's work is cast on the first of another maker, else on the same, so none is made up and no maker is named. The doors a
    /// template holds are declared beside it, from Work's own declarations, and refused by default so no other role gains them.</summary>
    public static (string? Text, string[] Copied, string[] Unfilled)? Copy(IReadOnlyList<SettingsFile> files, Place place, byte[]? disk, StringComparer variables)
    {
        // A home with no machine file has no account signed in: the casts cannot be filled, and it is said as when the accounts are none ready.
        if (disk is null) return (null, [], [.. Templates.Select(t => t.Key)]);
        if (files.FirstOrDefault(f => f.Scope == Scope.Machine && !f.Grants) is not { } machine) return null;
        // The disk can be ahead of what is in force (an edit not read yet, a read that failed): roles already there are the person's, and are not replaced.
        if (JsonNode.Parse(SettingsFile.Content(disk)) is not JsonObject root || root["roles"] is JsonObject { Count: > 0 }) return null;
        var primary = machine.Defaults.Cast;
        var remaining = machine.Accounts.Keys.Select(provider => primary.Provider is null || primary.Provider == provider
            ? primary with { Provider = provider, Account = null } : new Cast(provider));
        Cast[] choices = [primary, .. machine.Defaults.Next ?? [], .. remaining];
        // A choice is ready on an account the catalog checked, or with none where its driver has no sign-in.
        var ranked = choices.Where(c => c.Provider is not null).Distinct()
            .Select(c => Profile.Resolve(files, place, null, c, variables: variables))
            .Where(p => p.Refusal is null && (p.Selected is not null || machine.Catalog?.ReadyWithoutAccount(p.Cast.Provider!, p.Cast.Model) == true))
            .Select(p => p.Cast).DistinctBy(c => c.Provider).ToList();
        if (ranked.Count == 0) return (null, [], [.. Templates.Select(t => t.Key)]);
        var (roles, doors, refused) = (new JsonObject(), Within(root, "doors"), Within(Within(root, "defaults"), "doors"));
        var casts = new Dictionary<string, Cast>();
        foreach (var (name, template) in Templates)
        {
            var cast = template!["checks"]?.GetValue<string>() is { } checks
                ? ranked.FirstOrDefault(r => r.Provider != casts[checks].Provider, casts[checks]) : ranked[0];
            casts[name] = cast;
            // With no account, an account the defaults name is not inherited.
            var choice = new JsonObject { ["provider"] = cast.Provider, ["account"] = cast.Account is { } account ? account : false };
            if (cast.Provider != primary.Provider || cast.Model != primary.Model || cast.Effort != primary.Effort)
            {
                choice["model"] = cast.Model is { } model ? model : false;
                choice["effort"] = cast.Effort is { } effort ? effort : false;
            }
            var role = new JsonObject { ["cast"] = choice };
            var held = template["doors"]!.AsArray().Select(d => d!.GetValue<string>()).ToList();
            if (held.Count > 0) role["doors"] = new JsonObject();
            foreach (var door in held)
            {
                role["doors"]![door] = "allow";
                if (!doors.ContainsKey(door)) doors[door] = (WorkDoors[door] ?? RecordDoors[door])!.DeepClone();
                if (!refused.ContainsKey(door)) refused[door] = false;
            }
            role["instructions"] = template["instructions"]!.GetValue<string>();
            roles[name] = role;
        }
        root["roles"] = roles;
        return (SettingsEditor.Format(root), [.. Templates.Select(t => t.Key)], []);
    }

    static JsonObject Within(JsonObject parent, string key) => parent[key] as JsonObject ?? (JsonObject)(parent[key] = new JsonObject());
}
