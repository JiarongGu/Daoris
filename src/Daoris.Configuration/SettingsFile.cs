using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>`"full"`, the agent's own harness as free as without Daoris, or `"restricted"`, only Daoris's doors and never asked.</summary>
public enum Harness { Full, Restricted }

/// <summary>A door's cell: `false` (not provided, refused), `"ask"` or `"allow"`.</summary>
public enum Cell { Refused, Ask, Allow }

/// <summary>A tool, an MCP server, a plugin's interface or a rule on a class of the provider's own acts.</summary>
public enum DoorIs { Tool, Mcp, Plugin, Own }

/// <summary>The permission a grant approves, independent of the tool's description and arguments.</summary>
public sealed record Declaration(string Kind, DoorIs Is);

/// <summary>Authored cells apply by name. A grant allows only its approved declaration.</summary>
public sealed record DoorSetting(Cell Cell, Declaration? Approved = null);

/// <summary>Who plays the role.</summary>
public sealed record Cast(string? Provider = null, string? Model = null, string? Effort = null, string? Account = null)
{
    public Cast? OnAccount(string? name) => Account is null ? this with { Account = name } : Account == name ? this : null;
}

public sealed record Account(string Name, ImmutableSortedDictionary<string, string> Env, bool Enabled)
{
    public static string Id(string home, string? identity) => Hashes.Over(new { home, identity });
}

/// <summary>Keep an inherited account binding with the attempt when ordinary settings change.</summary>
public sealed record AccountCheck(string? Id, string? Refusal, KeyValuePair<string, string>? Binding);

/// <summary>The machine list in force and the driver's latest evidence about each home.
/// An unchecked account retains the provider's normal launch behaviour.</summary>
public interface IAccountCatalog
{
    void Configure(AccountSettings settings);
    AccountCheck Check(string provider, Account account, string? model);

    /// <summary>Whether the provider's driver has no sign-in and runs the model, so a cast with no configured account is ready as it stands.
    /// A provider whose driver signs in, or one the catalog does not know, is never assumed ready this way.</summary>
    bool ReadyWithoutAccount(string provider, string? model) => false;
}

public sealed record GeneralSettings(string Language = "system", string Theme = "system", string Layout = "reading", bool Notifications = true)
{
    public static IReadOnlyDictionary<string, string[]> Choices { get; } = new Dictionary<string, string[]>
    {
        ["language"] = ["system", "en", "zh-Hans"],
        ["theme"] = ["system", "light", "dark"],
        ["layout"] = ["reading", "wide"],
        ["notifications"] = ["true", "false"],
    };
}

public enum LimitStep { Account, Agent, Wait, Stop }

/// <summary>Whom a role may hand work to: a role at a workspace, in a repository or not.</summary>
public sealed record Delegate(string Role, string? Workspace = null, string? Repository = null)
{
    /// <summary>Any repository registered in <see cref="Workspace"/>, or one Work registers there for a part that asks to create it; no named one.</summary>
    public bool Projects { get; init; }

    /// <summary>The target a workspace's projects carry: the workspace's name, `\` and the empty repository name no registration bears, then `/` and the role,
    /// so it equals no exact <see cref="Target"/>; none for a name no workspace bears or no role.</summary>
    public static string? ProjectsTarget(string workspace, string role) =>
        role.Length > 0 && Scope.IsName(workspace) ? $"{workspace}\\/{role}" : null;

    /// <summary>The text this delegate's session carries for it.</summary>
    public string? Carried => Projects ? ProjectsTarget(Workspace!, Role) : Target(Workspace, Role, Repository);

    /// <summary>The one text a delegator's consumer carries for a target and Work compares a part's target with: the workspace's name, then `\` and
    /// the repository's name where it has one, then `/` and the role (the empty name for no workspace). Neither name holds `/` or `\`
    /// (<see cref="Scope.IsName"/>), so the first `/` parts the place from the role whatever the role holds, and a `\` before it is there only for a
    /// repository; a workspace or repository no scope can bear, or no role, has no target text at all.</summary>
    public static string? Target(string? workspace, string role, string? repository = null) =>
        role.Length > 0 && (workspace is null || Scope.IsName(workspace)) && (repository is null || Scope.IsName(repository))
            ? repository is null ? $"{workspace}/{role}" : $"{workspace}\\{repository}/{role}" : null;
}

public sealed record CompactionSettings(int? Threshold = null, int? Retain = null, Cast? Cast = null);

/// <summary>The defaults or a role's block, holding only the keys it sets; a variable of `env` set `false` is null, and a queue is served `true` or not
/// `false`.</summary>
public sealed record Block(Harness? Harness, ImmutableSortedDictionary<string, DoorSetting> Doors, ImmutableSortedDictionary<string, string?> Env, Cast Cast,
    ImmutableSortedDictionary<string, bool> Queues, CompactionSettings Compaction, ImmutableArray<LimitStep>? OnLimit, ImmutableArray<Cast>? Next,
    int? AskSeconds, string? Instructions)
{
    public bool Automatic { get; init; }
    /// <summary>The role's duty as others may read it, apart from its own instructions.</summary>
    public string? Description { get; init; }
    /// <summary>The roles this one may hand parts of its work to, each at its workspace and in its repository where it names one; a workspace left
    /// out is the repository's registration's, or the delegator's own for no repository.</summary>
    public ImmutableArray<Delegate>? Delegates { get; init; }
    /// <summary>Whether a reader's fix of the role's result goes back to it once (D43).</summary>
    public bool? ReviseOnce { get; init; }
    public bool ClearModel { get; init; }
    public bool ClearEffort { get; init; }
}

public enum ScopeKind { Person, Workspace, Repository, Room }
public sealed record ScopeChoice(string Id, string File, ScopeKind Kind, string? Name, bool Grants);
public sealed record ScopeGroup(ScopeKind Kind, bool CanCreate, IReadOnlyList<ScopeChoice> Choices);

/// <summary>Where a settings file applies: the machine, or a workspace, a repository or a room by name.</summary>
public sealed record Scope
{
    /// <summary>The folder under Daoris's home that holds every scope's files.</summary>
    public const string Folder = "settings";

    const string Workspaces = "workspaces", Repositories = "repositories", Rooms = "rooms", Grants = ".grants", Json = ".json";

    /// <summary>The scope's name in the folder: `machine`, or `workspaces/w`, `repositories/r` or `rooms/m`.</summary>
    public string Name { get; }
    public ScopeKind Kind { get; }
    internal int Depth => Kind switch { ScopeKind.Person => 0, ScopeKind.Workspace => 1, _ => 2 };
    readonly string member;
    static bool Reserved(string name) => name.EndsWith(Grants, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a workspace, a repository or a room can bear the name: its settings file is named for it alone, so it is nonempty, holds no
    /// `/` or `\` and does not end `.grants`.</summary>
    public static bool IsName(string name) => name.Length > 0 && name.IndexOfAny(['/', '\\']) < 0 && !Reserved(name);
    Scope(string folder, string name)
    {
        if (Reserved(name)) throw new ArgumentException($"the name {name} is refused: it is a grants file's, where a name not ending .grants is expected");
        Kind = folder switch { Workspaces => ScopeKind.Workspace, Repositories => ScopeKind.Repository, Rooms => ScopeKind.Room, _ => ScopeKind.Person };
        member = name;
        Name = folder.Length == 0 ? name : $"{folder}/{name}";
    }
    public static readonly Scope Machine = new("", "machine");
    public static Scope Workspace(string name) => new(Workspaces, name);
    public static Scope Repository(string name) => new(Repositories, name);
    public static Scope Room(string name) => new(Rooms, name);

    internal static string NewName(string? kind, string name) => kind switch
    {
        "workspace" => Workspace(name).Name,
        "repository" => Repository(name).Name,
        "room" => Room(name).Name,
        _ => throw new ArgumentException($"the scope {kind} is refused"),
    };

    internal static ScopeChoice Choice(string file)
    {
        var (scope, grants) = Of(file)!.Value;
        return new(Stem(file), file, scope.Kind, scope == Machine ? null : scope.member, grants);
    }

    /// <summary>The file a write names, as <see cref="File"/> names it: by its scope's <see cref="Name"/>, or with `.grants` after it for the grants beside
    /// it. A name no scope has is refused.</summary>
    public static string Named(string? name) => Of($"{Folder}/{name}{Json}") is ({ } scope, var grants) ? scope.File(grants) : throw new ArgumentException(
        $"the scope {name} is refused: it names no scope, where machine, or a workspace, a repository or a room by its folder and name, is expected");

    /// <summary>The file's name under Daoris's home: the scope's settings, or the grants beside them.</summary>
    public string File(bool grants) => $"{Folder}/{Name}{(grants ? Grants : "")}{Json}";

    internal static string Stem(string file) => file[(Folder.Length + 1)..^Json.Length];

    internal Place At(IEnumerable<SettingsFile> files, string? workspace) => Kind switch
    {
        ScopeKind.Workspace => new(member),
        ScopeKind.Repository => new(workspace ?? files.FirstOrDefault(f => f.Scope == this && !f.Grants)?.Registration?.Workspace,
            Repository: member),
        ScopeKind.Room => new(workspace, Room: member),
        _ => new(),
    };

    /// <summary>The scope a file under Daoris's home is named for, and whether it is the grants, as <see cref="File"/> names them; none for any other
    /// name.</summary>
    public static (Scope Scope, bool Grants)? Of(string file)
    {
        if (!file.StartsWith(Folder + "/", StringComparison.Ordinal) || !file.EndsWith(Json, StringComparison.Ordinal)) return null;
        var stem = Stem(file);
        var grants = stem.EndsWith(Grants, StringComparison.Ordinal);
        var (folder, name) = stem[..^(grants ? Grants.Length : 0)].Split('/') switch { [var n] => ("", n), [var f, var n] => (f, n), _ => ("", "") };
        Scope? scope = name.Length == 0 || Reserved(name) ? null : (folder, name) switch
        {
            ("", "machine") => Machine,
            (Workspaces, _) => Workspace(name),
            (Repositories, _) => Repository(name),
            (Rooms, _) => Room(name),
            _ => null,
        };
        return scope is null ? null : (scope, grants);
    }
}

/// <summary>One settings file, read: its doors declared, and its queues, each by its name with the kind it reads, a kind or a glob.</summary>
public sealed partial record SettingsFile(Scope Scope, bool Grants, Block Defaults, ImmutableSortedDictionary<string, Block> Roles,
    ImmutableSortedDictionary<string, Door> Doors, ImmutableSortedDictionary<string, string> Queues,
    ImmutableSortedDictionary<string, ImmutableArray<Account>> Accounts)
{
    public string Name => Scope.File(Grants);

    /// <summary>Read a service's own embedded declarations with the same reader as a person's settings.</summary>
    public static ImmutableSortedDictionary<string, Door> ReadDoors(Type owner, Services services, string file = "Doors.json")
    {
        using var reader = new StreamReader(owner.Assembly.GetManifestResourceStream(owner, file)!);
        return Read(services, reader.ReadToEnd(), Scope.Machine).Doors;
    }
    public GeneralSettings General { get; init; } = new();
    internal IAccountCatalog? Catalog { get; init; }

    static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static ReadOnlySpan<byte> Content(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes;

    /// <summary>A file's bytes, read as its text is: a UTF-8 BOM dropped first, and bytes that are not UTF-8 refused with one sentence naming the file.</summary>
    public static SettingsFile Read(Services services, byte[] content, Scope scope, bool grants = false)
    {
        string text;
        try { text = Strict.GetString(Content(content)); }
        catch (DecoderFallbackException) { throw new Reader(scope.File(grants), grants, services).Refused("it holds bytes that are not UTF-8", "UTF-8"); }
        return Read(services, text, scope, grants);
    }

    /// <summary>A file's text in its shape. A grants file holds approved declarations by role and door. A version other than 1, a key the shape does
    /// not hold or a value of the wrong kind is refused with one sentence naming the file, the key's path and what was expected.</summary>
    public static SettingsFile Read(Services services, string text, Scope scope, bool grants = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        var reader = new Reader(scope.File(grants), grants, services);
        JsonDocument json;
        try { json = JsonDocument.Parse(text); }
        catch (JsonException e) { throw reader.Refused($"it does not parse at line {e.LineNumber + 1}", "JSON"); }
        catch (ArgumentException e) when (e.InnerException is EncoderFallbackException) { throw reader.Undecodable(); }
        using (json) return reader.File(json.RootElement, scope);
    }

    sealed record GrantRole(SortedDictionary<string, Declaration> Doors);

    /// <summary>Replace only the approvals on this card. Other roles and doors retain the declarations
    /// originally approved, including those that no longer match the settings here.</summary>
    public static string Granted(IEnumerable<SettingsFile> files, Scope scope, string role, IReadOnlyDictionary<string, Declaration> approved) =>
        Granted(files.SingleOrDefault(f => f.Scope == scope && f.Grants), role, approved);

    internal static string Granted(SettingsFile? current, string role, IReadOnlyDictionary<string, Declaration> approved)
    {
        var roles = new SortedDictionary<string, GrantRole>(StringComparer.Ordinal);
        if (current is not null)
            foreach (var (name, block) in current.Roles)
            {
                var doors = new SortedDictionary<string, Declaration>(StringComparer.Ordinal);
                foreach (var (door, setting) in block.Doors) doors.Add(door, setting.Approved!);
                roles[name] = new(doors);
            }
        if (!roles.TryGetValue(role, out var selected)) roles[role] = selected = new(new(StringComparer.Ordinal));
        foreach (var (door, declaration) in approved) selected.Doors[door] = declaration;
        return JsonSerializer.Serialize(new { version = 1, roles }, Given.Wire);
    }

    /// <summary>A write's text for a file, by its name under Daoris's home, as the file will be read, checked against the file's bytes now (none where there
    /// is no file). Check the hash before restoring the editor's protected sources. Return the validated file and the exact text to write.</summary>
    public static (SettingsFile File, string Text) Replacing(Services services, string text, string file, string replaces, byte[]? now, bool editor = false)
    {
        var current = now is null ? "" : Hashes.Of(now);
        if (replaces != current)
            throw new InvalidOperationException($"{file} is refused: it replaces {(replaces == "" ? "no file" : replaces)}, where {(current == ""
                ? "there is no file now" : $"the file's hash now is {current}")}");
        var (scope, grants) = Scope.Of(file)!.Value;
        if (editor) text = SettingsEditor.Restore(file, text, now);
        return (Read(services, Encoding.UTF8.GetBytes(text), scope, grants), text);
    }

    /// <summary>Why the file is refused beside the others, none where it is not: a queue it declares that one of them declares with another kind, since a
    /// queue is one name with one kind across the settings. The sentence names both files.</summary>
    public string? Clash(IEnumerable<SettingsFile> others) => others.SelectMany(o => o.Queues.Where(q => Queues.GetValueOrDefault(q.Key) is { } mine && mine != q.Value)
        .Select(q => $"{Name} is refused: queues.{q.Key} is \"{Queues[q.Key]}\", where \"{q.Value}\", as {o.Name} declares it, is expected")).FirstOrDefault();

    sealed partial class Reader(string file, bool grants, Services services)
    {
        static readonly (string Json, Harness Value)[] Harnesses = [("\"full\"", Harness.Full), ("\"restricted\"", Harness.Restricted)];
        static readonly (string Json, Cell Value)[] Cells = [("false", Cell.Refused), ("\"ask\"", Cell.Ask), ("\"allow\"", Cell.Allow)];
        static readonly (string Json, DoorIs Value)[] Sorts = [("\"tool\"", DoorIs.Tool), ("\"mcp\"", DoorIs.Mcp), ("\"plugin\"", DoorIs.Plugin), ("\"own\"", DoorIs.Own)];
        static readonly (string Json, bool Value)[] Booleans = [("true", true), ("false", false)];
        static readonly (string Json, LimitStep Value)[] Steps = [("\"account\"", LimitStep.Account), ("\"agent\"", LimitStep.Agent),
            ("\"wait\"", LimitStep.Wait), ("\"stop\"", LimitStep.Stop)];
        static readonly string[] SummaryKeys = ["provider", "model", "effort"];
        static readonly string[] CastKeys = [.. SummaryKeys, "account"];
        static readonly string[] ScopeKeys = ["version", "defaults", "roles", "doors", "queues", "plugins", "outsideRules"];

        public FormatException Refused(string what, string expected) => new($"{file} is refused: {what}, where {expected} is expected");
        public FormatException Undecodable() => Refused("the JSON text cannot be decoded", "valid Unicode");

        // Escaped names and string values are decoded on access, after parsing succeeds.
        string Decode(Func<string?> read)
        {
            try { return read()!; }
            catch (InvalidOperationException) { throw Undecodable(); }
        }

        public SettingsFile File(JsonElement root, Scope scope)
        {
            var version = Shown(root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var v) ? v : default);
            if (version != "1") throw Refused($"version is {version}", "1");
            var top = Fields(root, "", grants ? ["version", "roles"] : scope == Scope.Machine ? [.. ScopeKeys, "accounts", "general"] :
                scope.Kind == ScopeKind.Repository ? [.. ScopeKeys, "repositoryFolder", "mainLine", "workspace"] : ScopeKeys);
            var settings = new SettingsFile(scope, grants, Block(top.GetValueOrDefault("defaults"), "defaults"), Map(top.GetValueOrDefault("roles"), "roles", Block),
                Map(top.GetValueOrDefault("doors"), "doors", (v, path) => Declaration(v, path, "doors.")), Map(top.GetValueOrDefault("queues"), "queues", Queue),
                Map(top.GetValueOrDefault("accounts"), "accounts", ReadAccounts));
            if (top.TryGetValue("general", out var general)) settings = settings with { General = General(general) };
            return grants ? settings : Extend(settings, top);
        }

        GeneralSettings General(JsonElement element)
        {
            var fields = Fields(element, "general", [.. GeneralSettings.Choices.Keys]);
            var defaults = new GeneralSettings();
            string Choice(string name, string fallback)
            {
                if (!fields.TryGetValue(name, out var value)) return fallback;
                var text = Text(value, $"general.{name}", "text");
                var options = GeneralSettings.Choices[name];
                return options.Contains(text) ? text : throw Refused($"general.{name} is {Shown(value)}", Listed(options));
            }
            return new(Choice("language", defaults.Language), Choice("theme", defaults.Theme), Choice("layout", defaults.Layout),
                fields.TryGetValue("notifications", out var enabled) ? One(Booleans, enabled, "general.notifications") : defaults.Notifications);
        }

        ImmutableArray<Account> ReadAccounts(JsonElement e, string at)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            return List<Account>(e, at, (item, path) =>
            {
                var keys = Fields(item, path, ["name", "env", "enabled"]);
                var name = Text(keys.GetValueOrDefault("name"), $"{path}.name", "a text");
                if (string.IsNullOrWhiteSpace(name) || !names.Add(name))
                    throw Refused($"{path}.name is \"{name}\"", "a distinct nonempty name for this provider");
                if (!keys.TryGetValue("env", out var env)) throw Refused($"{path}.env is missing", "an object");
                return new(name, Map(env, $"{path}.env", (v, key) => Text(v, key, "a text")),
                    !keys.TryGetValue("enabled", out var enabled) || One(Booleans, enabled, $"{path}.enabled"));
            });
        }

        Block Block(JsonElement e, string at)
        {
            var keys = Fields(e, at, grants ? ["doors"] : ["harness", "doors", "askSeconds", "env", "cast", "compaction", "queues", "onLimit", "instructions", "description", "delegates", "reviseOnce"]);
            var cast = Fields(keys.GetValueOrDefault("cast"), $"{at}.cast", [.. CastKeys, "next"]);
            bool Clear(string key) => cast.GetValueOrDefault(key).ValueKind == JsonValueKind.False && cast.Remove(key);
            var automatic = Clear("account");
            var clearModel = Clear("model");
            var clearEffort = Clear("effort");
            return new(keys.TryGetValue("harness", out var harness) ? One(Harnesses, harness, Join(at, "harness")) : null,
                Map(keys.GetValueOrDefault("doors"), Join(at, "doors"), (v, path) => grants
                    ? new DoorSetting(Cell.Allow, Declaration(v, path, $"{at}.doors.").Permission)
                    : new DoorSetting(One(Cells, v, path))),
                Map(keys.GetValueOrDefault("env"), Join(at, "env"), (v, path) => v.ValueKind == JsonValueKind.False ? null : Text(v, path, "a text or false")),
                ReadCast(cast, $"{at}.cast"),
                Map(keys.GetValueOrDefault("queues"), Join(at, "queues"), (v, path) => One(Booleans, v, path)),
                Compaction(keys.GetValueOrDefault("compaction"), Join(at, "compaction")),
                keys.TryGetValue("onLimit", out var steps) ? OnLimit(steps, $"{at}.onLimit") : null,
                cast.TryGetValue("next", out var next) ? List(next, $"{at}.cast.next", (v, path) => WholeCast(v, path, CastKeys)) : null,
                Positive(keys, at, "askSeconds", (int)Kernel.Core.AskWait.TotalSeconds),
                keys.TryGetValue("instructions", out var words) ? Text(words, Join(at, "instructions"), "a text") : null)
                { Automatic = automatic, ClearModel = clearModel, ClearEffort = clearEffort,
                    Description = keys.TryGetValue("description", out var duty) ? Text(duty, Join(at, "description"), "a text") : null,
                    ReviseOnce = keys.TryGetValue("reviseOnce", out var revise) ? One(Booleans, revise, Join(at, "reviseOnce")) : null,
                    Delegates = keys.TryGetValue("delegates", out var team) ? List(team, Join(at, "delegates"), (v, path) =>
                    {
                        var named = Fields(v, path, ["role", "workspace", "repository", "projects"]);
                        string? Named(string key) => named.TryGetValue(key, out var n) ? Text(n, $"{path}.{key}", "a nonempty text") is { Length: > 0 } t ? t
                            : throw Refused($"{path}.{key} is empty", "a nonempty text") : null;
                        string? ScopeName(string key)
                        {
                            var name = Named(key);
                            return name is null || Scope.IsName(name) ? name
                                : throw Refused($"{path}.{key} is \"{name}\"", $"a {key}'s name, without / or \\ and not ending .grants");
                        }
                        var (workspace, repository) = (ScopeName("workspace"), ScopeName("repository"));
                        var projects = named.TryGetValue("projects", out var any) && One(Booleans, any, $"{path}.projects");
                        if (projects && (workspace is null || repository is not null))
                            throw Refused($"{path}.projects is true " + (workspace is null ? "with no workspace" : "with a repository"),
                                "a workspace and no repository: its projects are every repository registered there");
                        return new Delegate(Named("role") ?? throw Refused($"{path}.role is missing", "a text"), workspace, repository) { Projects = projects };
                    }) : null };
        }

        ImmutableArray<LimitStep> OnLimit(JsonElement e, string at)
        {
            var steps = List(e, at, (v, path) => One(Steps, v, path));
            return steps.IsEmpty ? throw Refused($"{at} is empty", "at least one step") : steps;
        }

        Cast ReadCast(Dictionary<string, JsonElement> cast, string at)
        {
            string? Field(string key) => cast.TryGetValue(key, out var v) ? Text(v, Join(at, key), "a text") : null;
            return new(Field("provider"), Field("model"), Field("effort"), Field("account"));
        }

        Cast WholeCast(JsonElement e, string at, string[] keys)
        {
            var cast = ReadCast(Fields(e, at, keys), at);
            return cast.Provider is null ? throw Refused($"{at}.provider is missing", "a text") : cast;
        }

        int? Positive(Dictionary<string, JsonElement> keys, string at, string key, int max = int.MaxValue)
        {
            if (!keys.TryGetValue(key, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n > 0 && n <= max) return n;
            throw Refused($"{Join(at, key)} is {Shown(v)}", $"an integer from 1 to {max}");
        }

        CompactionSettings Compaction(JsonElement e, string at)
        {
            var keys = Fields(e, at, ["threshold", "retain", "cast"]);
            var cast = keys.TryGetValue("cast", out var c) ? WholeCast(c, Join(at, "cast"), SummaryKeys) : null;
            return new(Positive(keys, at, "threshold", 100), Positive(keys, at, "retain"), cast);
        }

        Door Declaration(JsonElement e, string at, string prefix)
        {
            var keys = Fields(e, at, grants ? ["kind", "is"] : ["kind", "is", "description", "input"]);
            var pattern = Kind(keys.GetValueOrDefault("kind"), Join(at, "kind"));
            var type = One(Sorts, keys.GetValueOrDefault("is"), Join(at, "is"));
            // Own rules govern the consumer's messages directly, including work and kernel calls.
            // Every offered door, including a dotted name, publishes by its whole key.
            var name = at[prefix.Length..];
            var publication = RuntimeProtocol.Act(name);
            if (type != DoorIs.Own && !Kernel.Glob.Word(pattern, publication))
                throw Refused($"{at}.kind is \"{pattern}\"", $"{publication} or a glob matching it");
            var door = new Door(pattern, type, Cell.Allow);
            if (keys.TryGetValue("description", out var description))
                door = door with { Description = Text(description, Join(at, "description"), "a text") };
            if (!keys.TryGetValue("input", out var input)) return door;
            if (name is RuntimeProtocol.HandBackDoor or RuntimeProtocol.HelperDoor or RuntimeProtocol.AskDoor or RuntimeProtocol.HandOverDoor)
                throw Refused($"it holds {at}.input", "the runtime's fixed argument schema for this door");
            try { return door with { Input = input }; }
            catch (JsonException error) { throw Refused($"{at}.input: {error.Message}", "a JSON schema for an argument object"); }
        }

        string Queue(JsonElement e, string at)
        {
            var kind = Kind(e, at);
            return services.Conflict(kind) is { } service
                ? throw Refused($"{at} matches {service}", "a kind outside the services") : kind;
        }

        /// <summary>A kind a door or a queue declares: a kind or a glob, never empty (a rule and a group need a kind).</summary>
        string Kind(JsonElement e, string at) =>
            e.ValueKind == JsonValueKind.String && Decode(e.GetString) is { Length: > 0 } kind ? kind : throw Refused($"{at} is {Shown(e)}", "a kind or a glob");

        /// <summary>An object's keys, none where it is absent; a key held twice is refused, and where keys are named, any other.</summary>
        Dictionary<string, JsonElement> Fields(JsonElement e, string at, string[]? keys = null)
        {
            if (e.ValueKind == JsonValueKind.Undefined) return [];
            if (e.ValueKind != JsonValueKind.Object) throw Refused($"{at} is {Shown(e)}", "an object");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var p in e.EnumerateObject())
            {
                var name = Decode(() => p.Name);
                if (keys is not null && !keys.Contains(name)) throw Refused($"it holds {Join(at, name)}", Listed(keys));
                if (!fields.TryAdd(name, p.Value)) throw Refused($"it holds {Join(at, name)} twice", "each key once");
            }
            return fields;
        }

        ImmutableSortedDictionary<string, T> Map<T>(JsonElement e, string at, Func<JsonElement, string, T> read) =>
            Fields(e, at).ToImmutableSortedDictionary(f => f.Key, f => read(f.Value, Join(at, f.Key)), StringComparer.Ordinal);

        ImmutableArray<T> List<T>(JsonElement e, string at, Func<JsonElement, string, T> read) =>
            e.ValueKind == JsonValueKind.Array ? [.. e.EnumerateArray().Select((v, i) => read(v, $"{at}[{i}]"))]
                : throw Refused($"{at} is {Shown(e)}", "an array");

        T One<T>((string Json, T Value)[] words, JsonElement e, string at) =>
            words.FirstOrDefault(w => w.Json == Shown(e)) is { Json: not null } word ? word.Value : throw Refused($"{at} is {Shown(e)}", Listed([.. words.Select(w => w.Json)]));

        string Text(JsonElement e, string at, string expected) => e.ValueKind == JsonValueKind.String ? Decode(e.GetString) : throw Refused($"{at} is {Shown(e)}", expected);

        string Shown(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Undefined => "missing",
            JsonValueKind.String => $"\"{Decode(e.GetString)}\"",
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "an array",
            _ => e.GetRawText(),
        };

        static string Join(string at, string key) => at == "" ? key : $"{at}.{key}";

        static string Listed(string[] words) => words.Length == 1 ? words[0] : $"{string.Join(", ", words[..^1])} or {words[^1]}";
    }
}
