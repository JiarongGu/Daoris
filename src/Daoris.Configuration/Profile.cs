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

    public static void RequireRepository(Consumer sender, string repository)
    {
        if (sender.Parent is null) return;
        if (sender.Attrs["place"] is not Value.Texts scopes || !scopes.V.Contains(Scope.Repository(repository).Name))
            throw new JsonException("Use your own repository.");
    }
}

/// <summary>Where a resolved key was set: the file's name and the key's path in it.</summary>
public sealed record Origin(string File, string Path);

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
    internal string? Refusal { get; init; }
    internal Account? Selected { get; init; }

    public const int DefaultAskSeconds = 300;
    public int AskSeconds { get; init; } = DefaultAskSeconds;
    public string? Instructions { get; init; }

    /// <summary>Over what the gate reads, including the wait on each asking rule.</summary>
    public string ProfileHash => Hashes.Over(new
    {
        Harness, Doors = Doors.ToDictionary(d => d.Key, d => new { d.Value.Kind, d.Value.Is, d.Value.Cell }), AskSeconds,
    });

    /// <summary>Hashes what the attempt receives, including its account choice and limit policy.</summary>
    public string GivenHash => Given.Of(null, this, "").GivenHash;

    /// <summary>A role's profile at a place: machine, workspace, repository or room, each scope's file then its grants; within each, the defaults
    /// then the role's block; later wins by key. A variable's `false` in `env` removes it and a later text restores it; a door's `false` stays,
    /// refused; a queue's `false` leaves it unserved. Before all, the full harness, every declared door `"allow"`, no queue served and nothing in
    /// `env`. Only ordinary declarations can replace a wider door. Independent outside constraints survive even grants.
    /// A queue's declaration says the one kind every file gives it (`SettingsFile.Clash`). A
    /// cell of a door, or a queue served, that no file here declares is not in the profile.</summary>
    public static Profile Resolve(IEnumerable<SettingsFile> files, Place place, string? role, Cast? requested = null,
        IReadOnlyCollection<string>? except = null, bool automatic = false, AccountLoad[]? load = null)
    {
        // A recorded choice must still resolve to that exact account before it can be used without a pin.
        var profile = Resolve(files, place, role, requested, except, null, load);
        return automatic ? profile with { Pinned = false } : profile;
    }

    internal static Profile Reload(IEnumerable<SettingsFile> files, Session live) =>
        Resolve(files, live.Place, live.Role, live.Given.Cast, null, live, null);

    static Profile Resolve(IEnumerable<SettingsFile> files, Place place, string? role, Cast? requested, IReadOnlyCollection<string>? except,
        Session? live, AccountLoad[]? load)
    {
        var chain = place.Chain(files);
        var (harness, cast, declared, cells, env, origins) = (Harness.Full, requested ?? new Cast(), new Dictionary<string, Door>(), new Dictionary<string, Cell>(),
            new Dictionary<string, string>(), new Dictionary<string, Origin>());
        var (queued, served) = (new Dictionary<string, string>(), new HashSet<string>());
        var earlier = new Dictionary<string, Declaration>();
        var compact = new CompactionSettings();
        var askSeconds = DefaultAskSeconds;
        string? instructions = null;
        var onLimit = DefaultOnLimit;
        ImmutableArray<Cast> next = [];
        foreach (var file in chain)
        {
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
            void Set(string key) => origins[key] = new(file.Name, $"{at}.{key}");
            if (block.Harness is { } h) { harness = h; Set("harness"); }
            if (block.Instructions is { } words) { instructions = words; Set("instructions"); }
            if (block.AskSeconds is { } seconds) { askSeconds = seconds; Set("askSeconds"); }
            foreach (var (door, setting) in block.Doors)
            {
                if (setting.Approved is { } approved && declared.GetValueOrDefault(door)?.Permission != approved)
                {
                    earlier[door] = approved;
                    continue;
                }
                if (setting.Approved is not null) earlier.Remove(door);
                cells[door] = setting.Cell;
                Set($"doors.{door}");
            }
            foreach (var (name, value) in block.Env)
            {
                if (value is null) { env.Remove(name); origins.Remove($"env.{name}"); }
                else { env[name] = value; Set($"env.{name}"); }
            }
            if (requested is null)
            {
                if (block.Cast.Provider is { } provider) { cast = cast with { Provider = provider }; Set("cast.provider"); }
                if (block.Cast.Model is { } model) { cast = cast with { Model = model }; Set("cast.model"); }
                if (block.Cast.Effort is { } effort) { cast = cast with { Effort = effort }; Set("cast.effort"); }
                if (block.Cast.Account is { } account) { cast = cast with { Account = account }; Set("cast.account"); }
            }
            if (block.Next is { } casts) { next = casts; Set("cast.next"); }
            if (block.OnLimit is { } steps) { onLimit = steps; Set("onLimit"); }
            if (block.Compaction.Threshold is { } threshold) { compact = compact with { Threshold = threshold }; Set("compaction.threshold"); }
            if (block.Compaction.Retain is { } retain) { compact = compact with { Retain = retain }; Set("compaction.retain"); }
            if (block.Compaction.Cast is { } summary) { compact = compact with { Cast = summary }; Set("compaction.cast"); }
            foreach (var (queue, serves) in block.Queues)
            {
                if (serves) { served.Add(queue); Set($"queues.{queue}"); }
                else { served.Remove(queue); origins.Remove($"queues.{queue}"); }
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
        static bool Holds(string key, string prefix, Func<string, bool> holds) => !key.StartsWith(prefix, StringComparison.Ordinal) || holds(key[prefix.Length..]);
        var profile = new Profile(harness, doors, env.ToImmutableSortedDictionary(StringComparer.Ordinal), cast, queues,
            origins.Where(o => Holds(o.Key, "doors.", doors.ContainsKey) && Holds(o.Key, "queues.", queues.ContainsKey))
                .ToImmutableSortedDictionary(StringComparer.Ordinal), compact == new CompactionSettings() ? null : compact, onLimit, next,
            live?.Given.Pinned ?? cast.Account is not null) { AskSeconds = askSeconds, Instructions = instructions };
        if (chain.Select(f => f.Refusal).OfType<string>().FirstOrDefault() is { } reason) return profile with { Refusal = reason };
        if (live is null) return profile.ChooseAccount(chain.FirstOrDefault(f => f.Scope == Scope.Machine && !f.Grants), except, load);

        // Reapply the live cast's home over the new ordinary environment.
        return live.Selected is { } selected ? profile.WithAccount(selected) : profile;
    }

    Profile WithAccount(Account account)
    {
        var names = account.Env.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shadowed = Env.Keys.Where(names.Contains).ToArray();
        return this with
        {
            Selected = account,
            Env = Env.RemoveRange(shadowed).SetItems(account.Env),
            Origins = Origins.RemoveRange(shadowed.Select(key => $"env.{key}")),
        };
    }

    Profile ChooseAccount(SettingsFile? machine, IReadOnlyCollection<string>? except, AccountLoad[]? load)
    {
        var provider = Cast.Provider;
        if (string.IsNullOrWhiteSpace(provider)) return Pinned ? this with { Refusal = "an account needs its provider" } : this;
        Profile Unavailable() => this with { Refusal = $"no account ready for {provider}" };
        if (machine is null || !machine.Accounts.TryGetValue(provider, out var accounts)) return Pinned ? Unavailable() : this;
        var account = accounts.Where(a => a.Enabled && except?.Contains(a.Name) != true && Cast.OnAccount(a.Name) is not null)
            .MinBy(a => load?.FirstOrDefault(n => n.Provider == provider && n.Account == a.Name)?.Sessions ?? 0);
        if (account is null) return Unavailable();
        var path = $"accounts.{provider}[{accounts.IndexOf(account)}]";
        var selected = WithAccount(account) with { Cast = Cast.OnAccount(account.Name)! };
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

    static IEnumerable<(SettingsFile File, string At, Block Block)> Blocks(SettingsFile file, string? role)
    {
        yield return (file, "defaults", file.Defaults);
        if (role is not null && file.Roles.TryGetValue(role, out var mine)) yield return (file, $"roles.{role}", mine);
    }
}
