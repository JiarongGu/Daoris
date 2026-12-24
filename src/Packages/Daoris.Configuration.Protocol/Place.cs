using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Configuration;

/// <summary>Where a session works: a workspace, and within it a repository or a room, each optional; never both, which prepare refuses.</summary>
public sealed record Place(string? Workspace = null, string? Repository = null, string? Room = null)
{
    /// <summary>The scopes whose files apply here, widest first.</summary>
    public IEnumerable<Scope> Scopes()
    {
        yield return Scope.Machine;
        if (Workspace is not null) yield return Scope.Workspace(Workspace);
        if (Repository is not null) yield return Scope.Repository(Repository);
        if (Room is not null) yield return Scope.Room(Room, Workspace);
    }

    /// <summary>The place as a session's attribute `place` holds it: its scopes by name, widest first, the machine's left out.</summary>
    public IEnumerable<string> Names => Scopes().Skip(1).Select(s => s.Name);

    public static Place FromNames(IEnumerable<string> names)
    {
        var place = new Place();
        foreach (var name in names)
        {
            if (Scope.Of($"settings/{name}.json") is not ({ } scope, false)) throw new JsonException("Invalid place.");
            place = scope.Kind switch
            {
                ScopeKind.Repository => place with { Repository = scope.Member },
                ScopeKind.Workspace => place with { Workspace = scope.Member },
                ScopeKind.Room => place with { Room = scope.Member, Workspace = scope.Owner ?? place.Workspace },
                _ => throw new JsonException("Invalid scope."),
            };
        }
        return place;
    }
}

/// <summary>A plugin's registration lies under every scope and is none to choose.</summary>
public enum ScopeKind { Person, Workspace, Repository, Room, Plugin }
public sealed record ScopeChoice(string Id, string File, ScopeKind Kind, string? Name, bool Grants)
{
    /// <summary>The workspace a room is in: with the name, what says which room it is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Workspace { get; init; }
}
public sealed record ScopeGroup(ScopeKind Kind, bool CanCreate, IReadOnlyList<ScopeChoice> Choices);

/// <summary>Where a settings file applies: the machine, or a workspace, a repository or a room by name; or the installed plugin it registers, by its
/// id. A room is a workspace's, so the two names together say which one: rooms of one name in two workspaces are two scopes. A room in no workspace is
/// one of its own.</summary>
public sealed record Scope
{
    /// <summary>The folder under Daoris's home that holds every scope's files.</summary>
    public const string Folder = "settings";

    const string Workspaces = "workspaces", Repositories = "repositories", Rooms = "rooms", Plugins = "plugins", Grants = ".grants", Json = ".json";

    /// <summary>The scope's name in the folder: `machine`, or `workspaces/w`, `repositories/r`, `rooms/w/m` (`rooms/m` in no workspace) or
    /// `plugins/p`.</summary>
    public string Name { get; }
    public ScopeKind Kind { get; }
    internal int Depth => Kind switch { ScopeKind.Plugin => -1, ScopeKind.Person => 0, ScopeKind.Workspace => 1, _ => 2 };
    /// <summary>What the workspace, the repository, the room or the plugin is called by itself.</summary>
    internal string Member { get; }
    /// <summary>The workspace a room is in, where it is in one.</summary>
    public string? Owner { get; }
    static bool Reserved(string name) => name.EndsWith(Grants, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a workspace, a repository or a room can bear the name: its settings file is named for it alone, so it is not blank, holds no
    /// `/`, `\` or control character and does not end `.grants`.</summary>
    public static bool IsName(string name) => !string.IsNullOrWhiteSpace(name) && !name.Any(c => c is '/' or '\\' || char.IsControl(c)) && !Reserved(name);
    Scope(string folder, string name, string? owner = null)
    {
        if (Reserved(name)) throw new ArgumentException($"the name {name} is refused: it is a grants file's, where a name not ending .grants is expected");
        Kind = folder switch { Workspaces => ScopeKind.Workspace, Repositories => ScopeKind.Repository, Rooms => ScopeKind.Room,
            Plugins => ScopeKind.Plugin, _ => ScopeKind.Person };
        (Member, Owner) = (name, owner);
        Name = folder.Length == 0 ? name : owner is null ? $"{folder}/{name}" : $"{folder}/{owner}/{name}";
    }
    public static readonly Scope Machine = new("", "machine");
    public static Scope Workspace(string name) => new(Workspaces, name);
    public static Scope Repository(string name) => new(Repositories, name);
    /// <summary>The room of the name in the workspace, or the one in none. Neither name can hold what parts the two.</summary>
    public static Scope Room(string name, string? workspace = null) => new[] { name, workspace }.FirstOrDefault(n => n is not null && !IsName(n)) is not { } wrong
        ? new(Rooms, name, workspace) : throw new ArgumentException($"the name {wrong} is refused, where a name without / or \\ and not ending .grants is expected");
    /// <summary>The same scope as someone in the workspace names it: a room said without its workspace is the one there.</summary>
    internal Scope In(string? workspace) => Kind == ScopeKind.Room && Owner is null ? Room(Member, workspace) : this;
    /// <summary>The registration of the plugin installed under the id: letters, digits, `-` and `_`.</summary>
    public static Scope Plugin(string id) => IsPlugin(id) ? new(Plugins, id) : throw new ArgumentException($"{id} is no plugin's id");
    /// <summary>The id of the plugin this registers, none for a scope.</summary>
    public string? PluginId => Kind == ScopeKind.Plugin ? Member : null;
    internal static bool IsPlugin(string id) => id.Length > 0 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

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
        return new(Stem(file), file, scope.Kind, scope == Machine ? null : scope.Member, grants) { Workspace = scope.Owner };
    }

    /// <summary>The file a write names, as <see cref="File"/> names it: by its scope's <see cref="Name"/>, or with `.grants` after it for the grants beside
    /// it. A room named without its workspace is the one in <paramref name="workspace"/>. A name no scope has is refused.</summary>
    public static string Named(string? name, string? workspace = null) => Of($"{Folder}/{name}{Json}") is ({ } scope, var grants)
        ? scope.In(workspace).File(grants) : throw new ArgumentException(
        $"the scope {name} is refused: it names no scope, where machine, or a workspace, a repository or a room by its folder and name, is expected");

    /// <summary>The file's name under Daoris's home: the scope's settings, or the grants beside them.</summary>
    public string File(bool grants) => $"{Folder}/{Name}{(grants ? Grants : "")}{Json}";

    internal static string Stem(string file) => file[(Folder.Length + 1)..^Json.Length];

    /// <summary>The scope a file under Daoris's home is named for, and whether it is the grants, as <see cref="File"/> names them; none for any other
    /// name.</summary>
    public static (Scope Scope, bool Grants)? Of(string file)
    {
        if (!file.StartsWith(Folder + "/", StringComparison.Ordinal) || !file.EndsWith(Json, StringComparison.Ordinal)) return null;
        var stem = Stem(file);
        var grants = stem.EndsWith(Grants, StringComparison.Ordinal);
        var (folder, owner, name) = stem[..^(grants ? Grants.Length : 0)].Split('/') switch
        {
            [var n] => ("", null, n),
            [var f, var n] => (f, null, n),
            [Rooms, var w, var n] when IsName(w) => (Rooms, w, n),
            _ => ("", (string?)null, ""),
        };
        Scope? scope = name.Length == 0 || Reserved(name) ? null : (folder, name) switch
        {
            ("", "machine") => Machine,
            (Workspaces, _) => Workspace(name),
            (Repositories, _) => Repository(name),
            (Rooms, _) when IsName(name) => Room(name, owner),
            (Plugins, _) when !grants && IsPlugin(name) => Plugin(name),
            _ => null,
        };
        return scope is null ? null : (scope, grants);
    }

    /// <summary>Whether a folder in the settings folder can hold scopes' files: one for each kind, and among the rooms one for each workspace's.</summary>
    internal static bool Holds(string path) => path is Workspaces or Repositories or Rooms or Plugins
        || path.StartsWith(Rooms + "/", StringComparison.Ordinal) && IsName(path[(Rooms.Length + 1)..]);
}
