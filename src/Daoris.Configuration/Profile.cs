using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>The runtime's snapshot for a prepare or explain, excluding the session choosing.</summary>
public sealed record AccountLoad(string Provider, string Account, int Sessions)
{
    public static string Body(IEnumerable<Cast> assignments) => JsonSerializer.Serialize(assignments
        .Where(c => c.Provider is not null && c.Account is not null)
        .CountBy(c => (c.Provider, c.Account))
        .Select(p => new AccountLoad(p.Key.Provider!, p.Key.Account!, p.Value)), Given.Wire);

    internal static AccountLoad[]? Read(string body) => body.Length == 0 ? null : JsonSerializer.Deserialize<AccountLoad[]>(body, Given.Wire);
}

/// <summary>Where a session works: a workspace, and within it a repository or a room, each optional; never both, which prepare refuses.</summary>
public sealed record Place(string? Workspace = null, string? Repository = null, string? Room = null)
{
    /// <summary>The scopes whose files apply here, widest first.</summary>
    public IEnumerable<Scope> Scopes()
    {
        yield return Scope.Machine;
        if (Workspace is not null) yield return Scope.Workspace(Workspace);
        if (Repository is not null) yield return Scope.Repository(Repository);
        if (Room is not null) yield return Scope.Room(Room);
    }

    /// <summary>The place as a session's attribute `place` holds it: its scopes by name, widest first, the machine's left out.</summary>
    public IEnumerable<string> Names => Scopes().Skip(1).Select(s => s.Name);

    internal List<SettingsFile> Chain(IEnumerable<SettingsFile> files)
    {
        var scopes = Scopes().ToList();
        return [.. files.Where(f => scopes.Contains(f.Scope)).OrderBy(f => scopes.IndexOf(f.Scope)).ThenBy(f => f.Grants)];
    }

    public static Place FromNames(IEnumerable<string> names)
    {
        var place = new Place();
        foreach (var name in names)
        {
            if (Scope.Of($"settings/{name}.json") is not ({ } scope, false)) throw new JsonException("Invalid place.");
            var member = scope.Name[(name.IndexOf('/') + 1)..];
            place = scope.Kind switch
            {
                ScopeKind.Repository => place with { Repository = member },
                ScopeKind.Workspace => place with { Workspace = member },
                ScopeKind.Room => place with { Room = member },
                _ => throw new JsonException("Invalid scope."),
            };
        }
        return place;
    }

    public static void RequireRepository(Consumer sender, string repository)
    {
        if (sender.Parent is null) return;
        if (repository.Length == 0) throw new JsonException("Name your repository.");
        if (sender.Attrs["place"] is not Value.Texts scopes || !scopes.V.Contains(Scope.Repository(repository).Name))
            throw new JsonException("Use your own repository.");
    }
}

/// <summary>Where a resolved key was set: the file's name and the key's path in it.</summary>
public sealed record Origin(string File, string Path);

/// <summary>Resolve discovery against the same snapshot and blocks as a launch.
/// An empty request leaves the provider open so every account, even a disabled one, can be inspected.</summary>
public sealed class AccountSettings(IReadOnlyList<SettingsFile> files, StringComparer? variables = null)
{
    /// <summary>How the system tells two variables apart, which the host gives (names as written when it gives none).</summary>
    public StringComparer Variables { get; } = variables ?? StringComparer.Ordinal;

    internal SettingsFile? Machine { get; } = files.FirstOrDefault(f => f.Scope == Scope.Machine && !f.Grants);

    // Null leaves the driver its own home. A declared list, even [], requires a match.
    public IEnumerable<Account>? Eligible(Cast cast, IReadOnlyCollection<string>? except = null)
    {
        if (cast.Provider is null || Machine is null || !Machine.Accounts.TryGetValue(cast.Provider, out var accounts))
            return cast.Account is null ? null : [];
        return accounts.Where(a => a.Enabled && except?.Contains(a.Name) != true && cast.OnAccount(a.Name) is not null);
    }

    public Place At(string scope, string? workspace) => Scope.Of(Scope.Named(scope))!.Value.Scope.At(files, workspace);

    public IEnumerable<(string Provider, Account Account)> Resolve(Place place, string? role)
    {
        if (Machine is null) yield break;
        var ordinary = Profile.Resolve(files, place, role, new Cast(), variables: Variables);
        foreach (var (provider, accounts) in Machine.Accounts)
        foreach (var account in accounts)
            yield return (provider, ordinary.Effective(account));
    }
}

/// <summary>A declared door and its cell.</summary>
public sealed record Door(string Kind, DoorIs Is, Cell Cell)
{
    internal Declaration Permission => new(Kind, Is);
    public string? Description { get; init; }
    public Plugin? Plugin { get; init; }
    readonly DoorSchema? schema;
    public JsonElement? Input { get => schema?.Source; init => schema = value is { } input ? new(input) : null; }
    public void ValidateInput(JsonElement arguments) => schema?.Validate(arguments);

    // Evidence for an ask only. It changes neither the gate hash nor the run's givens.
    internal Declaration? Earlier { get; init; }
}

/// <summary>What a session of a role at a place is given and allowed. Each key a file set keeps its origin under its name here (`harness`,
/// `doors.&lt;door&gt;`, `env.&lt;variable&gt;`, `cast.&lt;field&gt;`, `onLimit`, `compaction.&lt;field&gt;`, `queues.&lt;queue&gt;`), a key with none being Daoris's default, and each declaration
/// of a door or a queue here under `declared.doors.&lt;door&gt;` or `declared.queues.&lt;queue&gt;`, whether the role serves the queue or not. The queues are
/// those the role serves, each with the kind it reads.</summary>
public sealed record Profile(Harness Harness, ImmutableSortedDictionary<string, Door> Doors, ImmutableSortedDictionary<string, string> Env, Cast Cast,
    ImmutableSortedDictionary<string, string> Queues, ImmutableSortedDictionary<string, Origin> Origins, CompactionSettings? Compaction,
    ImmutableArray<LimitStep> OnLimit, ImmutableArray<Cast> Next, bool Pinned)
{
    internal static readonly ImmutableArray<LimitStep> DefaultOnLimit = [LimitStep.Account, LimitStep.Agent, LimitStep.Wait];

    /// <summary>The doors every role is given before any file: `hand_back` and Work's `status`, declared in `BuiltIn.json`, each allowed until a setting
    /// refuses it with `false` or a file redeclares it. A built-in declaration has no origin, as no other default has.</summary>
    public static ImmutableSortedDictionary<string, Door> BuiltInDoors { get; } =
        SettingsFile.ReadDoors(typeof(Profile), new(), "BuiltIn.json");

    internal string? Refusal { get; init; }
    internal Account? Selected { get; init; }
    internal string? AccountId { get; init; }
    /// <summary>How the system tells two variables apart, as the profile was resolved under it.</summary>
    internal StringComparer Variables { get; init; } = StringComparer.Ordinal;

    public const int DefaultAskSeconds = 300;
    public int AskSeconds { get; init; } = DefaultAskSeconds;
    public string? Instructions { get; init; }
    public string? Description { get; init; }
    /// <summary>Whom the role may hand work to, each at the workspace it works at, named or none, and in its repository where it names one.</summary>
    public ImmutableArray<Delegate> Delegates { get; init; } = [];
    /// <summary>Whether a reader's fix of this role's result goes back to it once before the person sees it. Off by default.</summary>
    public bool ReviseOnce { get; init; }

    /// <summary>Over what the gate reads, including the wait on each asking rule.</summary>
    public string ProfileHash => Hashes.Over(new
    {
        Harness, Doors = Doors.ToDictionary(d => d.Key, d => new { d.Value.Kind, d.Value.Is, d.Value.Cell }), AskSeconds,
    });

    /// <summary>Hashes what the attempt receives, including its account choice and limit policy.</summary>
    public string GivenHash => Given.Of(null, this, "").GivenHash;

    /// <summary>A role's profile at a place: machine, workspace, repository or room, each scope's file then its grants; within each, the defaults
    /// then the role's block; later wins by key. A variable's `false` in `env` removes it and a later text restores it; a door's `false` stays,
    /// refused; a queue's `false` leaves it unserved. Before all, the full harness, the built-in doors, every declared door `"allow"`, no queue served and nothing in
    /// `env`. Only ordinary declarations can replace a wider door. Independent outside constraints survive even grants.
    /// A queue's declaration says the one kind every file gives it (`SettingsFile.Clash`). A
    /// cell of a door, or a queue served, that no file here declares is not in the profile.
    /// A variable's names are told apart as <paramref name="variables"/> says, the system's rule: where it takes two names for one variable, a
    /// later name replaces the earlier, and an account's shadows the role's (names as written where none is given).</summary>
    public static Profile Resolve(IEnumerable<SettingsFile> files, Place place, string? role, Cast? requested = null,
        IReadOnlyCollection<string>? except = null, bool automatic = false, AccountLoad[]? load = null, StringComparer? variables = null)
    {
        // A recorded choice must still resolve to that exact account before it can be used without a pin.
        var profile = Resolve(files, place, role, requested, except, null, load, variables);
        return automatic ? profile with { Pinned = false } : profile;
    }

    internal static Profile Reload(IEnumerable<SettingsFile> files, Session live, StringComparer? variables = null) =>
        Resolve(files, live.Place, live.Role, live.Given.Cast, null, live, null, variables);

    internal static Profile Inspect(IEnumerable<SettingsFile> files, Place place, string? role, SettingHistory history, StringComparer? variables = null) =>
        Resolve(files, place, role, null, null, null, null, variables, history);

    static Profile Resolve(IEnumerable<SettingsFile> files, Place place, string? role, Cast? requested, IReadOnlyCollection<string>? except,
        Session? live, AccountLoad[]? load, StringComparer? given, SettingHistory? history = null)
    {
        var variables = given ?? StringComparer.Ordinal;
        var chain = place.Chain(files);
        var (harness, cast, declared, cells, env, origins) = (Harness.Full, requested ?? new Cast(), new Dictionary<string, Door>(BuiltInDoors), new Dictionary<string, Cell>(),
            new Dictionary<string, string>(), new Dictionary<string, Origin>());
        var (queued, served) = (new Dictionary<string, string>(), new HashSet<string>());
        var earlier = new Dictionary<string, Declaration>();
        var compact = new CompactionSettings();
        var askSeconds = DefaultAskSeconds;
        string? instructions = null, description = null;
        var reviseOnce = false;
        ImmutableArray<Delegate> delegates = [];
        var onLimit = DefaultOnLimit;
        ImmutableArray<Cast> next = [];
        foreach (var file in chain)
        {
            if (role is null) history?.Declarations(file);
            foreach (var (name, declaration) in file.Doors) (declared[name], origins[$"declared.doors.{name}"]) = (declaration, new(file.Name, $"doors.{name}"));
            foreach (var (name, addition) in file.Additions)
            {
                declared.Add(name, addition.Door);
                origins[$"declared.doors.{name}"] = addition.Origin;
            }
            foreach (var (name, kind) in file.Queues) (queued[name], origins[$"declared.queues.{name}"]) = (kind, new(file.Name, $"queues.{name}"));
        }
        foreach (var (file, at, block) in chain.SelectMany(f => Blocks(f, role)))
        {
            void Set(string key, bool remove = false)
            {
                history?.Record(file, at, key, remove ? Contribution.Removes : Contribution.Sets);
                if (remove) origins.Remove(key);
                else origins[key] = new(file.Name, $"{at}.{key}");
            }
            if (block.Harness is { } h) { harness = h; Set("harness"); }
            if (block.Instructions is { } words) { instructions = words; Set("instructions"); }
            if (block.Description is { } duty) { description = duty; Set("description"); }
            if (block.Delegates is { } team) { delegates = [.. team.Select(d => Receiving(files, place, d))]; Set("delegates"); }
            if (block.ReviseOnce is { } revise) { reviseOnce = revise; Set("reviseOnce"); }
            if (block.AskSeconds is { } seconds) { askSeconds = seconds; Set("askSeconds"); }
            foreach (var (door, setting) in block.Doors)
            {
                if (setting.Approved is { } approved && declared.GetValueOrDefault(door)?.Permission != approved)
                {
                    earlier[door] = approved;
                    history?.Record(file, at, $"doors.{door}", Contribution.Ignored);
                    continue;
                }
                if (setting.Approved is not null) earlier.Remove(door);
                cells[door] = setting.Cell;
                if (declared.ContainsKey(door)) Set($"doors.{door}");
                else history?.Record(file, at, $"doors.{door}", Contribution.Ignored);
            }
            foreach (var (name, value) in block.Env)
            {
                // Another spelling of the same variable is replaced, its origin with it.
                if (env.Keys.FirstOrDefault(key => key != name && variables.Equals(key, name)) is { } spelled)
                {
                    env.Remove(spelled);
                    origins.Remove($"env.{spelled}");
                }
                if (value is null) env.Remove(name);
                else env[name] = value;
                Set($"env.{name}", remove: value is null);
            }
            if (requested is null)
            {
                if (block.Cast.Provider is { } provider) { cast = cast with { Provider = provider }; Set("cast.provider"); }
                if (block.Cast.Model is { } model) { cast = cast with { Model = model }; Set("cast.model"); }
                if (block.Cast.Effort is { } effort) { cast = cast with { Effort = effort }; Set("cast.effort"); }
                if (block.Cast.Account is { } account) { cast = cast with { Account = account }; Set("cast.account"); }
                if (block.Automatic) { cast = cast with { Account = null }; Set("cast.account", remove: true); }
                if (block.ClearModel) { cast = cast with { Model = null }; Set("cast.model", remove: true); }
                if (block.ClearEffort) { cast = cast with { Effort = null }; Set("cast.effort", remove: true); }
            }
            if (block.Next is { } casts) { next = casts; Set("cast.next"); }
            if (block.OnLimit is { } steps) { onLimit = steps; Set("onLimit"); }
            if (block.Compaction.Threshold is { } threshold) { compact = compact with { Threshold = threshold }; Set("compaction.threshold"); }
            if (block.Compaction.Retain is { } retain) { compact = compact with { Retain = retain }; Set("compaction.retain"); }
            if (block.Compaction.Cast is { } summary) { compact = compact with { Cast = summary }; Set("compaction.cast"); }
            foreach (var (queue, serves) in block.Queues)
            {
                if (serves) served.Add(queue);
                else served.Remove(queue);
                if (queued.ContainsKey(queue)) Set($"queues.{queue}", remove: !serves);
                else history?.Record(file, at, $"queues.{queue}", Contribution.Ignored);
            }
        }
        // Outside constraints are independent rules, applied after every personal cell and grant.
        foreach (var file in chain)
            foreach (var (name, addition) in file.Additions.Where(p => p.Value.Door.Is == DoorIs.Own))
            {
                cells[name] = addition.Door.Cell;
                origins[$"doors.{name}"] = addition.Origin;
            }
        var doors = declared.ToImmutableSortedDictionary(d => d.Key,
            d => d.Value with { Cell = cells.GetValueOrDefault(d.Key, Cell.Allow), Earlier = earlier.GetValueOrDefault(d.Key) },
            StringComparer.Ordinal);
        var queues = served.Where(queued.ContainsKey).ToImmutableSortedDictionary(q => q, q => queued[q], StringComparer.Ordinal);
        var profile = new Profile(harness, doors, env.ToImmutableSortedDictionary(StringComparer.Ordinal), cast, queues,
            origins.ToImmutableSortedDictionary(StringComparer.Ordinal), compact == new CompactionSettings() ? null : compact, onLimit, next,
            live?.Given.Pinned ?? cast.Account is not null)
            { AskSeconds = askSeconds, Instructions = Team(files, instructions, delegates), Description = description, Delegates = delegates, ReviseOnce = reviseOnce,
              Variables = variables };
        if (chain.Select(f => f.Refusal).OfType<string>().FirstOrDefault() is { } reason) return profile with { Refusal = reason };
        if (live is null) return profile.ChooseAccount(new(chain, variables), except, load, history);

        // Reapply the live cast's home over the new ordinary environment.
        return live.Selected is { } selected ? profile.WithAccount(selected) with { AccountId = live.Given.AccountId } : profile;
    }

    internal Account Effective(Account account) => account with { Env = WithAccount(account).Env };

    Profile WithAccount(Account account, SettingHistory? history = null)
    {
        var names = account.Env.Keys.ToHashSet(Variables);
        var shadowed = Env.Keys.Where(names.Contains).ToArray();
        if (history is not null)
            foreach (var name in shadowed)
                if (names.TryGetValue(name, out var key) && key != name) history.Shadow(name, key);
        return this with
        {
            Selected = account,
            Env = Env.RemoveRange(shadowed).SetItems(account.Env),
            Origins = Origins.RemoveRange(shadowed.Select(key => $"env.{key}")),
        };
    }

    Profile ChooseAccount(AccountSettings settings, IReadOnlyCollection<string>? except, AccountLoad[]? load, SettingHistory? history)
    {
        var provider = Cast.Provider;
        if (string.IsNullOrWhiteSpace(provider)) return Pinned ? this with { Refusal = "an account needs its provider" } : this;
        if (settings.Eligible(Cast, except) is not { } candidates) return this;
        var machine = settings.Machine!;
        string? reason = null;
        var eligible = new List<(Account Account, AccountCheck? Check)>();
        foreach (var candidate in candidates)
        {
            var check = machine.Catalog?.Check(provider, Effective(candidate), Cast.Model);
            if (check?.Refusal is { } why) reason ??= why;
            else eligible.Add((candidate, check));
        }
        if (eligible.Count == 0) return this with { Refusal = reason ?? $"no account ready for {provider}" };
        var (account, evidence) = eligible.MinBy(a => load?.FirstOrDefault(n => n.Provider == provider && n.Account == a.Account.Name)?.Sessions ?? 0);
        var path = $"accounts.{provider}[{machine.Accounts[provider].IndexOf(account)}]";
        var selected = WithAccount(account, history) with { Cast = Cast.OnAccount(account.Name)!, AccountId = evidence?.Id };
        if (evidence?.Binding is { } binding)
            selected = selected with { Selected = account with { Env = account.Env.SetItem(binding.Key, binding.Value) } };
        var origins = selected.Origins.ToBuilder();
        if (!Pinned) origins["cast.account"] = new(machine.Name, $"{path}.name");
        foreach (var key in account.Env.Keys) origins[$"env.{key}"] = new(machine.Name, $"{path}.env.{key}");
        return selected with { Origins = origins.ToImmutable() };
    }

    /// <summary>The scopes of the place, widest first, where the doors granted to the role in the scope's grants would each resolve to `allow`: a cell set
    /// after the grant, in a narrower file, overrides it there. None for no door.</summary>
    public static IReadOnlyList<Scope> Offered(Services services, IReadOnlyList<SettingsFile> files, Place place, string role, IReadOnlyCollection<string> doors)
    {
        if (doors.Count == 0) return [];
        var current = Resolve(files, place, role).Doors;
        if (!doors.All(current.ContainsKey)) return [];
        var approved = doors.ToDictionary(name => name, name => current[name].Permission);
        return [.. place.Scopes().Where(scope => Resolve([.. files.Where(f => f.Scope != scope || !f.Grants),
            SettingsFile.Read(services, SettingsFile.Granted(files, scope, role, approved), scope, grants: true)], place, role).Doors is var resolved
            && doors.All(door => resolved[door].Cell == Cell.Allow))];
    }

    // A delegate works at the workspace it names; else one in a repository works at the registration's, where Work opens its task, and any
    // other at the delegator's.
    static Delegate Receiving(IEnumerable<SettingsFile> files, Place sender, Delegate d) => d.Projects ? d : d with
    {
        Workspace = d.Repository is { } repository ? Scope.Repository(repository).At(files, d.Workspace).Workspace
            : d.Workspace ?? sender.Workspace,
    };

    // A delegator reads each delegate's description where it works, never the delegate's instructions.
    static string? Team(IEnumerable<SettingsFile> files, string? instructions, ImmutableArray<Delegate> delegates)
    {
        if (delegates.IsEmpty) return instructions;
        string Duty(Place place, string role) => place.Chain(files).SelectMany(f => Blocks(f, role))
            .Select(b => b.Block.Description).LastOrDefault(t => t is not null) ?? "(no description)";
        var lines = delegates.Select(d =>
        {
            var duty = Duty(new(d.Workspace, d.Repository), d.Role);
            if (!d.Projects)
                return $"- {d.Role}" + (d.Workspace is { } place ? $" in {place}" : "")
                    + (d.Repository is { } repository ? $" on repository {repository}" : "") + $": {duty}";

            var registered = files.Select(f => f.Registration).OfType<Repository>()
                .Where(r => r.Workspace == d.Workspace).OrderBy(r => r.Name, StringComparer.Ordinal)
                .Select(r => $"\n  - {r.Name}: {Duty(new(d.Workspace, r.Name), d.Role)}");
            return $"- {d.Role} in {d.Workspace} on any repository registered there: {duty}"
                + "\n  Registered repositories:" + string.Concat(registered.DefaultIfEmpty(" none yet."))
                + "\n  Use the existing repository for that project. To start a new one, give the part a new repository name,"
                + $" workspace \"{d.Workspace}\" and \"create\": true.";
        });
        return (string.IsNullOrEmpty(instructions) ? "" : instructions + "\n\n")
            + "You may hand parts of the work to these roles with split, naming each one's role and workspace, and its repository where it has one;"
            + " each works from its own setting:\n"
            + string.Join("\n", lines);
    }

    static IEnumerable<(SettingsFile File, string At, Block Block)> Blocks(SettingsFile file, string? role)
    {
        yield return (file, "defaults", file.Defaults);
        if (role is not null && file.Roles.TryGetValue(role, out var mine)) yield return (file, $"roles.{role}", mine);
    }
}
