using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>A tool, an MCP server, a plugin's interface or a rule on a class of the provider's own acts.</summary>
public enum DoorIs { Tool, Mcp, Plugin, Own }

/// <summary>The permission a grant approves, independent of the tool's description and arguments.</summary>
public sealed record Declaration(string Kind, DoorIs Is);

/// <summary>Authored cells apply by name. A grant allows only its approved declaration.</summary>
public sealed record DoorSetting(Cell Cell, Declaration? Approved = null);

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

    /// <summary>Whether the cast's driver can run its model under these rules on the provider's own acts, and without writing where the role only reads.
    /// A catalog that knows no driver holds nothing against a cast.</summary>
    bool Carries(Cast cast, OwnRules own, bool readOnly) => true;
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

/// <summary>Whom a role may hand work to: a role at a workspace, in a repository or not.</summary>
public sealed record Delegate(string Role, string? Workspace = null, string? Repository = null)
{
    /// <summary>The one room of the workspace it covers. A delegate at a workspace covers every room there, so none is named for that.</summary>
    public string? Room { get; init; }

    /// <summary>Any repository registered in <see cref="Workspace"/>, or one Work registers there for a part that asks to create it; no named one.
    /// With no workspace, any project of the person's: every workspace by itself, every registered repository, and a new one in a workspace the part names.</summary>
    public bool Projects { get; init; }

    internal Place Place => new(Workspace, Repository, Room);

    /// <summary>Whether work handed to it can meet whoever is usual at the place: there, in a room of its workspace, or anywhere in the workspace the place is.</summary>
    internal bool Meets(Place at) => Projects ? Workspace is null || at.Workspace == Workspace
        : at == Place || at.Workspace == Workspace && (at is { Repository: null, Room: null } || at.Room is not null && this is { Repository: null, Room: null });

    /// <summary>The target a workspace's projects carry: the workspace's name, `\` and the empty repository name no registration bears, then `/` and the role,
    /// so it equals no exact <see cref="Target"/>; none for a name no workspace bears or no role. Any project's has the empty name for the workspace too.</summary>
    public static string? ProjectsTarget(string? workspace, string role) =>
        role.Length > 0 && (workspace is null || Scope.IsName(workspace)) ? $"{workspace}\\/{role}" : null;

    /// <summary>What a target says, for whoever reads why a part was refused.</summary>
    public static string Reads(string target)
    {
        var cut = target.IndexOf('/');
        var (place, role) = (target[..cut], target[(cut + 1)..]);
        return place.Split('\\') switch
        {
            ["", "", var room] => $"{role} in room {room}",
            [var workspace, "", var room] => $"{role} in room {room} of {workspace}",
            ["", ""] => $"{role} in any project",
            [var workspace, ""] => $"{role} on any repository in {workspace}",
            ["", var repository] => $"{role} of {repository}",
            [var workspace, var repository] => $"{role} of {repository} in {workspace}",
            _ => place.Length == 0 ? role : $"{role} in {place}",
        };
    }

    /// <summary>The text this delegate's session carries for it.</summary>
    public string? Carried => Projects ? ProjectsTarget(Workspace, Role) : Target(Workspace, Role, Repository, Room);

    /// <summary>The one text a delegator's consumer carries for a target and Work compares a part's target with: the workspace's name, then `\` and
    /// the repository's name where it has one, then `/` and the role (the empty name for no workspace). Neither name holds `/` or `\`
    /// (<see cref="Scope.IsName"/>), so the first `/` parts the place from the role whatever the role holds, and a `\` before it is there only for a
    /// repository, or for a room, whose name follows the empty repository name and one more `\`; a name no scope can bear, or no role, has no target
    /// text at all.</summary>
    public static string? Target(string? workspace, string role, string? repository = null, string? room = null) =>
        role.Length > 0 && new[] { workspace, repository, room }.All(name => name is null || Scope.IsName(name))
            ? (room, repository) switch
            {
                (null, null) => $"{workspace}/{role}",
                (null, _) => $"{workspace}\\{repository}/{role}",
                _ => $"{workspace}\\{repository}\\{room}/{role}",
            } : null;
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
    /// <summary>The parts of the setup its maker's program already has that this block names, from each place (note 117).</summary>
    public ImmutableArray<SetupPart>? Personal { get; init; }
    public ImmutableArray<SetupPart>? Project { get; init; }
    public bool ClearModel { get; init; }
    public bool ClearEffort { get; init; }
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
    /// <summary>Those the person named, by id. Only the machine's file holds them, since they belong to the person and to no project.</summary>
    public ImmutableSortedDictionary<string, Companion> Companions { get; init; } = ImmutableSortedDictionary<string, Companion>.Empty;
    /// <summary>Whom the person usually works with at this workspace, repository or room, by the companion's id. None there for one a wider place names who is
    /// not usual here.</summary>
    public ImmutableSortedDictionary<string, Regular?> Regulars { get; init; } = ImmutableSortedDictionary<string, Regular?>.Empty;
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
        CheckReplaced(file, replaces, now);
        var (scope, grants) = Scope.Of(file)!.Value;
        if (editor) text = SettingsEditor.Restore(file, text, now);
        return (Read(services, Encoding.UTF8.GetBytes(text), scope, grants), text);
    }

    internal static void CheckReplaced(string file, string replaces, byte[]? now)
    {
        var current = now is null ? "" : Hashes.Of(now);
        if (replaces != current)
            throw new InvalidOperationException($"{file} is refused: it replaces {(replaces == "" ? "no file" : replaces)}, where {(current == ""
                ? "there is no file now" : $"the file's hash now is {current}")}");
    }

    /// <summary>Why the file is refused beside the others, none where it is not: a queue it declares that one of them declares with another kind, since a
    /// queue is one name with one kind across the settings. The sentence names both files.</summary>
    public string? Clash(IEnumerable<SettingsFile> others) => others.SelectMany(o => o.Queues.Where(q => Queues.GetValueOrDefault(q.Key) is { } mine && mine != q.Value)
        .Select(q => $"{Name} is refused: queues.{q.Key} is \"{Queues[q.Key]}\", where \"{q.Value}\", as {o.Name} declares it, is expected")).FirstOrDefault();

    /// <summary>The values a block's key takes where it takes one of a few, for an editor to offer; none for any other key.</summary>
    internal static string[]? Choices(string key) => key switch
    {
        "harness" => Reader.Words(Reader.Harnesses),
        "reviseOnce" => Reader.Words(Reader.Booleans),
        "doors" => [.. Reader.Words(Reader.Cells).Reverse()],
        _ => null,
    };

    sealed partial class Reader(string file, bool grants, Services services)
    {
        public static string[] Words<T>((string Json, T Value)[] options) => [.. options.Select(o => o.Json.Trim('"'))];
        public static readonly (string Json, Harness Value)[] Harnesses = [("\"full\"", Harness.Full), ("\"restricted\"", Harness.Restricted)];
        public static readonly (string Json, Cell Value)[] Cells = [("false", Cell.Refused), ("\"ask\"", Cell.Ask), ("\"allow\"", Cell.Allow)];
        static readonly (string Json, DoorIs Value)[] Sorts = [("\"tool\"", DoorIs.Tool), ("\"mcp\"", DoorIs.Mcp), ("\"plugin\"", DoorIs.Plugin), ("\"own\"", DoorIs.Own)];
        public static readonly (string Json, bool Value)[] Booleans = [("true", true), ("false", false)];
        // Which projects a delegate covers: none but the place it names, those of its workspace, or any of the person's.
        enum Reach { Named, Workspace, Any }
        static readonly (string Json, Reach Value)[] Reaches = [("true", Reach.Workspace), ("false", Reach.Named), ("\"any\"", Reach.Any)];
        static readonly (string Json, LimitStep Value)[] Steps = [("\"account\"", LimitStep.Account), ("\"agent\"", LimitStep.Agent),
            ("\"wait\"", LimitStep.Wait), ("\"stop\"", LimitStep.Stop)];
        static readonly (string Json, SetupPart Value)[] Parts = [("\"instructions\"", SetupPart.Instructions), ("\"skills\"", SetupPart.Skills),
            ("\"plugins\"", SetupPart.Plugins), ("\"mcp\"", SetupPart.Mcp), ("\"settings\"", SetupPart.Settings)];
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
            var top = Fields(root, "", grants ? ["version", "roles"] : scope == Scope.Machine ? [.. ScopeKeys, "accounts", "companions", "general"] :
                scope.Kind == ScopeKind.Repository ? [.. ScopeKeys, "regulars", "repositoryFolder", "mainLine", "workspace"] :
                scope.Kind == ScopeKind.Plugin ? ["version", "plugin", "doors", "defaults"] : [.. ScopeKeys, "regulars"]);
            var settings = new SettingsFile(scope, grants, Block(top.GetValueOrDefault("defaults"), "defaults"), Map(top.GetValueOrDefault("roles"), "roles", Block),
                Map(top.GetValueOrDefault("doors"), "doors", (v, path) => Declaration(v, path, "doors.")), Map(top.GetValueOrDefault("queues"), "queues", Queue),
                Map(top.GetValueOrDefault("accounts"), "accounts", ReadAccounts));
            if (top.TryGetValue("general", out var general)) settings = settings with { General = General(general) };
            if (top.TryGetValue("companions", out var named)) settings = settings with { Companions = Companions(named) };
            if (top.TryGetValue("regulars", out var usual)) settings = settings with { Regulars = Map(usual, "regulars", Regular) };
            if (scope.PluginId is { } plugin) return Registered(settings, plugin, top);
            settings = settings with { Plugins = Switches(top) };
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

        ImmutableSortedDictionary<string, Companion> Companions(JsonElement element) => Fields(element, "companions").ToImmutableSortedDictionary(f => f.Key, f =>
        {
            var at = Join("companions", f.Key);
            if (string.IsNullOrWhiteSpace(f.Key)) throw Refused("it holds a companion without an id", "a nonempty id");
            var keys = Fields(f.Value, at, ["name", "instructions", "avatar", "met"]);
            var name = Text(keys.GetValueOrDefault("name"), $"{at}.name", "a nonempty text");
            return new Companion(f.Key, string.IsNullOrWhiteSpace(name) ? throw Refused($"{at}.name is empty", "a nonempty text") : name.Trim(),
                keys.TryGetValue("instructions", out var words) ? Text(words, $"{at}.instructions", "a text") : "")
                {
                    Avatar = keys.TryGetValue("avatar", out var picture) ? Picture(picture, $"{at}.avatar") : null,
                    Met = keys.TryGetValue("met", out var met) ? Text(met, $"{at}.met", "a text") : null,
                };
        }, StringComparer.Ordinal);

        // A person reads the refusal, so it never holds the picture's own text.
        string Picture(JsonElement e, string at)
        {
            var expected = $"a base64 data URL of a {Listed(Companion.Pictures)} picture";
            var text = Text(e, at, expected);
            return Companion.Picture(text) is null ? throw Refused($"{at} is no such picture", expected) : text;
        }

        // The id is not looked up here: a companion who is removed leaves the project's settings standing.
        Regular? Regular(JsonElement e, string at)
        {
            if (e.ValueKind == JsonValueKind.False) return null;
            var keys = Fields(e, at, ["role", "for"]);
            string? Said(string key) => keys.TryGetValue(key, out var words) ? Text(words, $"{at}.{key}", "a text").Trim() is { Length: > 0 } said ? said : null : null;
            return new(at[(at.IndexOf('.') + 1)..], Said("role"), Said("for"));
        }

        ImmutableArray<Account> ReadAccounts(JsonElement e, string at)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            return List<Account>(e, at, (item, path) =>
            {
                var keys = Fields(item, path, ["name", "env", "enabled", "site"]);
                var name = Text(keys.GetValueOrDefault("name"), $"{path}.name", "a text");
                if (string.IsNullOrWhiteSpace(name) || !names.Add(name))
                    throw Refused($"{path}.name is \"{name}\"", "a distinct nonempty name for this provider");
                if (!keys.TryGetValue("env", out var env)) throw Refused($"{path}.env is missing", "an object");
                return new(name, Map(env, $"{path}.env", (v, key) => Text(v, key, "a text")),
                    !keys.TryGetValue("enabled", out var enabled) || One(Booleans, enabled, $"{path}.enabled"))
                    { Site = !keys.TryGetValue("site", out var site) ? null : Text(site, $"{path}.site", "a nonempty text") is { Length: > 0 } named ? named
                        : throw Refused($"{path}.site is empty", "a nonempty text") };
            });
        }

        Block Block(JsonElement e, string at)
        {
            var keys = Fields(e, at, grants ? ["doors"] : ["harness", "doors", "askSeconds", "env", "cast", "compaction", "queues", "onLimit", "instructions", "description", "delegates", "reviseOnce", "setup"]);
            var cast = Fields(keys.GetValueOrDefault("cast"), $"{at}.cast", [.. CastKeys, "next"]);
            bool Clear(string key) => cast.GetValueOrDefault(key).ValueKind == JsonValueKind.False && cast.Remove(key);
            var setup = Fields(keys.GetValueOrDefault("setup"), $"{at}.setup", ["personal", "project"]);
            ImmutableArray<SetupPart>? Brings(string from) => setup.TryGetValue(from, out var parts)
                ? [.. List(parts, $"{at}.setup.{from}", (v, path) => One(Parts, v, path)).Distinct()] : null;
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
                { Automatic = automatic, ClearModel = clearModel, ClearEffort = clearEffort, Personal = Brings("personal"), Project = Brings("project"),
                    Description = keys.TryGetValue("description", out var duty) ? Text(duty, Join(at, "description"), "a text") : null,
                    ReviseOnce = keys.TryGetValue("reviseOnce", out var revise) ? One(Booleans, revise, Join(at, "reviseOnce")) : null,
                    Delegates = keys.TryGetValue("delegates", out var team) ? List(team, Join(at, "delegates"), (v, path) =>
                    {
                        var named = Fields(v, path, ["role", "workspace", "repository", "room", "projects"]);
                        string? Named(string key) => named.TryGetValue(key, out var n) ? Text(n, $"{path}.{key}", "a nonempty text") is { Length: > 0 } t ? t
                            : throw Refused($"{path}.{key} is empty", "a nonempty text") : null;
                        string? ScopeName(string key)
                        {
                            var name = Named(key);
                            return name is null || Scope.IsName(name) ? name
                                : throw Refused($"{path}.{key} is \"{name}\"", $"a {key}'s name, without / or \\ and not ending .grants");
                        }
                        var (workspace, repository, room) = (ScopeName("workspace"), ScopeName("repository"), ScopeName("room"));
                        var reach = named.TryGetValue("projects", out var any) ? One(Reaches, any, $"{path}.projects") : Reach.Named;
                        var projects = reach != Reach.Named;
                        if (room is not null && (repository is not null || projects))
                            throw Refused($"{path}.room is \"{room}\" with {(projects ? "projects" : "a repository")}", "a room by itself or with its workspace");
                        if (reach == Reach.Any && (workspace ?? repository) is not null)
                            throw Refused($"{path}.projects is \"any\" with a {(workspace is null ? "repository" : "workspace")}", "no place beside it: it covers them all");
                        if (reach == Reach.Workspace && (workspace is null || repository is not null))
                            throw Refused($"{path}.projects is true " + (workspace is null ? "with no workspace" : "with a repository"),
                                "a workspace and no repository: its projects are every repository registered there");
                        return new Delegate(Named("role") ?? throw Refused($"{path}.role is missing", "a text"), workspace, repository) { Projects = projects, Room = room };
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
            if (name is RuntimeProtocol.HandBackDoor or RuntimeProtocol.HelperDoor or RuntimeProtocol.AskDoor or RuntimeProtocol.HandOverDoor
                or RuntimeProtocol.SourceDoor)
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
