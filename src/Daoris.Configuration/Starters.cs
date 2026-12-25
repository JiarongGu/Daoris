using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>The starter roles (note 56 G, D39 point 3): a lead, a builder and a reviewer for project work, and a writer and a reader for plain work (note 49), each a template of instructions, what others read of it, the doors
/// it needs, the templates it may hand parts to where it works and in any project, and the template whose work it checks, if any; none names a maker. A template is never read as a setting. It is copied once into the person's machine file, its cast written from the accounts signed in
/// then, and from then on the role is the person's: a new build changes none. The doors every role holds by build, `hand_back` and `status`, are not a
/// template. What a template's door is stays with whoever serves it (<see cref="Doors"/>).</summary>
static class Starters
{
    static readonly JsonObject Templates = Embedded("Starters.json")["roles"]!.AsObject();
    // The runtime serves hand_over and declares it in no file of its own, so its declaration stands beside the templates.
    static readonly JsonObject[] Declared = [.. new[] { "WorkDoors.json", "RecordDoors.json", "Starters.json" }.Select(f => Embedded(f)["doors"]!.AsObject())];

    static readonly string[] Named = [.. Templates.SelectMany(t => Held(t.Value!)).Distinct()];

    /// <summary>What reaches only work handed out from its caller's own conversation or task, which Work sees to. A role has these as it has `split`, until a
    /// setting speaks of them (note 224), so no template names one and a copy writes neither.</summary>
    public static ImmutableArray<string> WithSplit { get; } = ["redirect", "stop"];

    /// <summary>The doors a template names and what goes with `split`, each as whoever serves it declares it. Any role can be given one: a setting says only its cell, whoever made the role.</summary>
    public static ImmutableSortedDictionary<string, Door> Doors { get; } = Declaring([.. Named, .. WithSplit]);

    /// <summary>What any role can be told to do, and none does before the person has said yes to it: to go on with work that somebody else has or left (note 226).
    /// A setting can allow or refuse it, as any other.</summary>
    public static ImmutableSortedDictionary<string, Door> Asking { get; } = Declaring(["reassign"]);

    static ImmutableSortedDictionary<string, Door> Declaring(IEnumerable<string> doors) => SettingsFile.Read(new(), new JsonObject
    {
        ["version"] = 1,
        ["doors"] = new JsonObject(doors.Select(door => KeyValuePair.Create(door, (JsonNode?)Declared.Select(d => d[door]).OfType<JsonNode>().First().DeepClone()))),
    }.ToJsonString(), Scope.Machine).Doors;

    static IEnumerable<string> Held(JsonNode template) => template["doors"]!.AsArray().Select(d => d!.GetValue<string>());

    static JsonNode Embedded(string name)
    {
        using var stream = typeof(Starters).Assembly.GetManifestResourceStream($"Daoris.Configuration.{name}")!;
        return JsonNode.Parse(stream)!;
    }

    /// <summary>What a task at the place needs: no settings file there declares a role, a grants file's approvals being no declaration, and none is refused.</summary>
    public static bool Needed(IReadOnlyList<SettingsFile> files, Place place) =>
        place.Chain(files).All(f => f.Refusal is null && (f.Grants || f.Roles.Count == 0));

    /// <summary>The machine file's text with the templates copied into it, and the names copied; no text where no account is ready or none can carry a template (the templates then left out, named as unfilled, with why), and none where the file is not there to
    /// write into or already declares roles. A maker the person chose whose driver has no sign-in is ready with no account. The ready casts are ranked in the person's order: their default cast, its alternatives, then the
    /// other makers by name. A template is cast on the first that can carry it; one that checks another template's work on the first of another maker that can read without writing, else on the same, so none is made up and
    /// no maker is named. An account is written only where the person named it: any other cast keeps the choice among its maker's accounts open.
    /// Who takes over is the person's order where they gave one, an empty one included. Without one it is every other ready maker, unless a cast fixed on an account stands alone at any scope: nothing they did not list
    /// joins that. A role is given only the doors its template names, also where the person's file declares one of them for everybody. What goes with `split` is left as that file has it.</summary>
    public static (string? Text, string[] Copied, string[] Unfilled, string? Why)? Copy(Services services, IReadOnlyList<SettingsFile> files, Place place, byte[]? disk, StringComparer variables)
    {
        // A home with no machine file has no account signed in: the casts cannot be filled, and it is said as when the accounts are none ready.
        if (disk is null) return Nobody();
        if (files.FirstOrDefault(f => f.Scope == Scope.Machine && !f.Grants) is not { } machine) return null;
        // The disk can be ahead of what is in force (an edit not read yet, a read that failed): roles already there are the person's, and are not replaced.
        if (JsonNode.Parse(SettingsFile.Content(disk)) is not JsonObject root || root["roles"] is JsonObject { Count: > 0 }) return null;
        var (primary, stated) = (machine.Defaults.Cast, machine.Defaults.Next);
        Cast[] named = [.. (stated ?? []).Prepend(primary).Where(c => c.Provider is not null).Distinct()];
        // A cast on an account the person fixed is all they gave: the accounts they did not list stay out of it.
        IEnumerable<Cast> remaining = primary is { Provider: not null, Account: not null } ? [] : machine.Accounts.Keys.Select(provider =>
            primary.Provider is null || primary.Provider == provider ? primary with { Provider = provider, Account = null } : new Cast(provider));
        // A choice is ready on an account the catalog checked, or with none where its driver has no sign-in.
        var ready = named.Concat(remaining).Distinct().Where(c => Profile.Resolve(files, place, null, c, variables: variables) is { Refusal: null } p
            && (p.Selected is not null || machine.Catalog?.ReadyWithoutAccount(p.Cast.Provider!, p.Cast.Model) == true)).ToList();
        if (ready.Count == 0) return Nobody();
        var alone = files.Any(f => !f.Grants && f.Defaults is { Cast.Account: not null, Next: null });
        IEnumerable<Cast> following = stated is { IsEmpty: false } ? named : stated is null && !alone ? ready.DistinctBy(c => c.Provider) : [];
        var roles = new JsonObject();
        var casts = new Dictionary<string, Cast>();
        foreach (var (name, template) in Templates)
        {
            var profile = Profile.Resolve(files, place, name, new Cast(), variables: variables);
            var own = Plans.Preview(Given.Of(null, profile, ""), profile, name, place, services).Own;
            var checks = template!["checks"]?.GetValue<string>();
            var maker = checks is null ? null : casts.GetValueOrDefault(checks)?.Provider;
            bool Carries(Cast c) => machine.Catalog?.Carries(c, own, readOnly: checks is not null) != false;
            if (ready.Where(Carries).OrderBy(c => c.Provider == maker).FirstOrDefault() is not { } cast) continue;
            casts.Add(name, cast);
            // With no account, an account the defaults name is not inherited.
            var choice = new JsonObject { ["provider"] = cast.Provider, ["account"] = cast.Account is { } account ? account : false };
            if (cast.Provider != primary.Provider || cast.Model != primary.Model || cast.Effort != primary.Effort)
            {
                choice["model"] = cast.Model is { } model ? model : false;
                choice["effort"] = cast.Effort is { } effort ? effort : false;
            }
            // The maker whose work it checks comes last: a reading there is better than none, and is marked as one.
            var next = following.Where(c => c != cast && (checks is null || Carries(c))).OrderBy(c => c.Provider == maker).ToArray();
            if (next.Length > 0 || stated is not null) choice["next"] = JsonSerializer.SerializeToNode(next, Given.Wire);
            var role = new JsonObject { ["description"] = template["description"]!.GetValue<string>(), ["cast"] = choice };
            role["doors"] = new JsonObject(Held(template).Select(door => KeyValuePair.Create(door, (JsonNode?)"allow")));
            role["instructions"] = template["instructions"]!.GetValue<string>();
            // Respect a policy in force or just written, including false.
            if (template["reviseOnce"] is { } revise && !profile.Origins.ContainsKey("reviseOnce")
                && root["defaults"]?["reviseOnce"] is null)
                role["reviseOnce"] = revise.GetValue<bool>();
            roles[name] = role;
        }
        // A colleague may occur later in the templates. Offer only roles that were actually filled.
        var unfilled = Templates.Select(t => t.Key).Except(casts.Keys).ToArray();
        if (casts.Count == 0)
        {
            string[] makers = [.. ready.Select(c => c.Provider!).Distinct()];
            return (null, [], unfilled, $"{string.Join(" and ", makers)} {(makers.Length == 1 ? "is" : "are")} ready but cannot take one as the settings stand, "
                + $"which most often means a model has to be named for {(makers.Length == 1 ? "it" : "them")}");
        }
        foreach (var name in casts.Keys)
            if (Templates[name]!["delegates"] is JsonArray team)
            {
                IEnumerable<string> Filled(JsonNode? names) => (names as JsonArray ?? []).Select(t => t!.GetValue<string>()).Where(casts.ContainsKey);
                roles[name]!["delegates"] = new JsonArray([.. Filled(team).Select(colleague => new JsonObject { ["role"] = colleague }),
                    .. Filled(Templates[name]!["projects"]).Select(colleague => new JsonObject { ["role"] = colleague, ["projects"] = "any" })]);
            }
        // A door the file declares itself is everybody's until it says otherwise.
        foreach (var door in Named.Where(door => root["doors"]?[door] is not null && root["defaults"]?["doors"]?[door] is null))
            Within(Within(root, "defaults"), "doors")[door] = false;
        root["roles"] = roles;
        return (SettingsEditor.Format(root), [.. casts.Keys], unfilled, null);
        static (string?, string[], string[], string?) Nobody() =>
            (null, [], [.. Templates.Select(t => t.Key)], "no ready account is signed in to cast the templates from");
    }

    static JsonObject Within(JsonObject parent, string key) => parent[key] as JsonObject ?? (JsonObject)(parent[key] = new JsonObject());
}
