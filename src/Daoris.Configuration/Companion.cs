using System.Buffers.Text;
using System.Collections.Immutable;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Someone in particular the person works with, by an id that no renaming changes. A role says what the work is and what it may do.
/// This says who does it, so it holds no permission, cast or place.</summary>
public sealed record Companion(string Id, string Name, string Instructions)
{
    /// <summary>The picture the person gave them, as a data URL. The window draws it, and nothing an agent is handed holds it.</summary>
    public string? Avatar { get; init; }

    /// <summary>The conversation the person kept them from (note 167), as the window names it. The window leads back there and tells that they are kept already.
    /// No agent is handed it.</summary>
    public string? Met { get; init; }

    // The picker writes a thumbnail. An imported picture can be the original.
    internal static readonly string[] Pictures = ["PNG", "JPEG", "WebP", "GIF"];

    /// <summary>The kind and size of a picture kept as a data URL, none for anything else.</summary>
    internal static (string Kind, int Size)? Picture(string text) => text.Split(',', 2) is [var head, var data]
        && Pictures.Select(p => "image/" + p.ToLowerInvariant()).FirstOrDefault(kind => head == $"data:{kind};base64") is { } kind
        && Base64.IsValid(data, out var size) && size > 0 ? (kind, size) : null;

    static readonly JsonSerializerOptions plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A companion's entry in the settings. What is edited holds the picture whole, and each value that is only read names its kind and size.</summary>
    internal static ResolvedSetting Told(ResolvedSetting row)
    {
        static SettingValue Brief(SettingValue entry)
        {
            if (entry.Value is not { } text || JsonNode.Parse(text) is not JsonObject one || (string?)one["avatar"] is not { } avatar || Picture(avatar) is not var (kind, size)) return entry;
            one["avatar"] = $"{kind}, {Kilobytes(size)} KB";
            return entry with { Value = one.ToJsonString(plain) };
        }
        return row with { Effective = Brief(row.Effective), Declarations = [.. row.Declarations.Select(d => d with { Source = Brief(d.Source) })] };
    }

    internal static int Kilobytes(int size) => (size + 1023) >> 10;

    internal static Companion Of(IEnumerable<SettingsFile> settings, string id) =>
        settings.Select(f => f.Companions.GetValueOrDefault(id)).OfType<Companion>().FirstOrDefault()
            ?? throw new ArgumentException($"the settings name no companion {id}");

    /// <summary>A profile as this one takes it up: the same rules, and who they are after what the role is told.</summary>
    internal Profile Take(Profile profile) => profile with
    {
        Named = Name,
        Instructions = (string.IsNullOrEmpty(profile.Instructions) ? "" : profile.Instructions + "\n\n") + $"You are {Name}. "
            + "You stay the same one in every role, project and model the person gives you."
            + (string.IsNullOrWhiteSpace(Instructions) ? "" : "\n" + Instructions)
            + "\nYour role and the project you are in decide what is done here and how, also where you would do it differently. Being who you are permits nothing.",
    };
}

/// <summary>Someone the person usually works with at a project, by the companion's id: the role they usually have there and what they are there for, where the
/// person said either. It is a suggestion. It keeps nobody else out and permits nothing.</summary>
public sealed record Regular(string Companion, string? Role = null, string? For = null)
{
    /// <summary>Whoever is usual where these files apply. A narrower place adds to a wider one, says it anew or leaves someone out.</summary>
    internal static IReadOnlyList<Regular> At(IEnumerable<SettingsFile> chain)
    {
        var here = new OrderedDictionary<string, Regular>();
        foreach (var (id, one) in chain.SelectMany(f => f.Regulars))
            if (one is null) here.Remove(id);
            else here[id] = one;
        return [.. here.Values];
    }
}

/// <summary>A project and whoever is usual there, those of its workspace included.</summary>
public sealed record RegularPlace(string? Workspace, string? Repository, string? Room, IReadOnlyList<Regular> People)
{
    /// <summary>Every project whose own or whose workspace's settings say who is usual.</summary>
    internal static IReadOnlyList<RegularPlace> All(IReadOnlyList<SettingsFile> files) => [.. from file in files
        where !file.Grants && file.Scope.Kind is ScopeKind.Workspace or ScopeKind.Repository or ScopeKind.Room
        let place = file.Scope.At(files, null)
        let chain = place.Chain(files)
        where chain.Any(f => f.Regulars.Count > 0)
        select new RegularPlace(place.Workspace, place.Repository, place.Room, Regular.At(chain))];
}

/// <summary>What a place's own settings say of somebody: what they usually are and do there, or that they are not there although their workspace has them.
/// The duty is the role's at that place, for one that does not say what for.</summary>
public sealed record Post(string Where, string? Role = null, string? For = null, string? Duty = null, bool Out = false)
{
    internal Place Place { get; init; } = new();

    internal static string Named(Place p) => (p.Room ?? p.Repository) is { } name
        ? (p.Room is null ? "repository " : "room ") + name + (p.Workspace is { } at ? $" of {at}" : "") : p.Workspace ?? "no project";

    internal string Line => Out ? $"\n  - not in {Where}" : $"\n  - in {Where}" + (Role is null ? "" : $", usually {Role}") + (For is null ? "" : $": {For}");
}

/// <summary>A companion as an agent is told of them: the id it names them by, who they are, and what they do here and elsewhere. A session's consumer carries
/// them beside the roles it may hand work to, so a change in the settings reaches an open conversation with the next reload.</summary>
public sealed record Mate(string Id, string Name, string Ways, Post? Here, ImmutableArray<Post> Elsewhere)
{
    internal const string Attr = "companions";
    const int Glance = 200;

    /// <summary>Everyone the person named, whoever is usual at the place first, each with every other post they have. What a role is told at its start and what
    /// it looks up later are both read from this list.</summary>
    internal static ImmutableArray<Mate> At(IEnumerable<SettingsFile> files, Place here, Func<Place, string, string?> duty)
    {
        var named = files.SelectMany(f => f.Companions.Values).ToArray();
        if (named.Length == 0) return [];
        var usual = Regular.At(here.Chain(files));
        Scope[] applies = [.. here.Scopes()];
        Post Held(Place at, Regular one) => new(Post.Named(at), one.Role, one.For is null ? null : Brief(one.For),
            one is { For: null, Role: { } role } && duty(at, role) is { } does ? Brief(does) : null) { Place = at };
        // A place that repeats its workspace's word says nothing of its own, and what holds here is told as here.
        var posts = (from file in files
                     where file.Regulars.Count > 0
                     let at = file.Scope.At(files, null)
                     let around = file.Scope.Kind == ScopeKind.Workspace || at.Workspace is null ? null
                         : files.FirstOrDefault(f => !f.Grants && f.Scope == Scope.Workspace(at.Workspace))?.Regulars
                     from entry in file.Regulars
                     where entry.Value != around?.GetValueOrDefault(entry.Key)
                         && (entry.Value is null || !applies.Contains(file.Scope) || !usual.Contains(entry.Value))
                     select (entry.Key, Post: entry.Value is { } one ? Held(at, one) : new Post(Post.Named(at), Out: true) { Place = at })).ToLookup(p => p.Key, p => p.Post);
        Mate Told(Companion one, Regular? post) => new(one.Id, one.Name, Brief(one.Instructions), post is null ? null : Held(here, post), [.. posts[one.Id]]);
        return [.. usual.SelectMany(r => named.Where(c => c.Id == r.Companion).Select(c => Told(c, r))),
            .. named.Where(c => usual.All(r => r.Companion != c.Id)).Select(c => Told(c, null))];
    }

    static string Brief(string text) => text.Trim().Split('\n', 2)[0].Trim() is var line && line.Length > Glance ? line[..Glance] + "…" : line;

    internal static Value Carried(ImmutableArray<Mate> mates) => Value.List(mates.Select(m => JsonSerializer.Serialize(m, Given.Wire)));

    // None where the sender carries nobody: the person's window, a helper, or an agent of someone who has named no companions.
    static Mate[]? Known(Consumer? sender) => sender?.Attrs[Attr] is Value.Texts told ? [.. told.V.Select(t => JsonSerializer.Deserialize<Mate>(t, Given.Wire)!)] : null;

    string Line(IEnumerable<Post> elsewhere) => $"\n- {Name}, companion {Id}" + (Here?.Role is { } role ? $", usually {role}" : "")
        + ((Here?.For ?? Ways) is { Length: > 0 } about ? $": {about}" : "") + string.Concat(elsewhere.Select(p => p.Line));

    /// <summary>Whoever a role can meet through those it may hand work to: everyone usual here, and those usual where a part can go.</summary>
    internal static (string Here, string Elsewhere) Reached(ImmutableArray<Mate> mates, ImmutableArray<Delegate> delegates)
    {
        var (here, elsewhere) = ("", "");
        foreach (var mate in mates)
        {
            // The one place a delegate names is no way to somebody who was taken out of it.
            var open = delegates.Where(d => !mate.Elsewhere.Any(p => p.Out && p.Place == d.Place)).ToArray();
            Post[] posts = [.. mate.Elsewhere.Where(p => open.Any(d => d.Meets(p.Place)))];
            if (mate.Here is not null) here += mate.Line(posts);
            else if (posts.Any(p => !p.Out)) elsewhere += mate.Line(posts);
        }
        return (here, elsewhere);
    }

    /// <summary>Who there is for the sender now, where each works and as what, and whom its role may hand work to, in words.</summary>
    public static string Listed(Consumer? sender)
    {
        if (Known(sender) is not { Length: > 0 } all) return "No companions can be named from here.";
        string Of(string title, bool usual) => string.Concat(all.Where(m => m.Here is not null == usual).Select(m => m.Line(m.Elsewhere))) is { Length: > 0 } some ? title + some : "";
        // A role many hold is explained once.
        var duties = string.Concat(all.SelectMany(m => m.Here is null ? m.Elsewhere : m.Elsewhere.Insert(0, m.Here)).Where(p => p.Duty is not null)
            .GroupBy(p => (p.Role, p.Duty), p => p.Where).Select(g => $"\n- {g.Key.Role} in {string.Join(", ", g.Distinct())}: {g.Key.Duty}"));
        var may = sender!.Attrs["delegates"] is Value.Texts { V: { IsEmpty: false } targets }
            ? $"Contacts for your role: {string.Join("; ", targets.Select(Delegate.Reads))}. To choose somebody in particular, give their id as companion beside the role."
            : "Your role has no delegates.";
        return string.Join("\n\n", new[] { Of("Usually here:", true), Of("Others the person has named:", false),
            duties.Length == 0 ? "" : "What these roles do there:" + duties, may }.Where(t => t.Length > 0));
    }

    /// <summary>What the person calls this one, where the sender knows whom they named.</summary>
    public static string? Called(Consumer? sender, string id) => Known(sender)?.FirstOrDefault(m => m.Id == id)?.Name;

    /// <summary>Why the sender cannot name this one, none where it can or where nothing says who there is.</summary>
    public static string? Missing(Consumer? sender, string id) => Known(sender) is not { } all || all.Any(m => m.Id == id) ? null
        : $"The person has named no companion {id}. There is: {string.Join(", ", all.Select(m => $"{m.Name} ({m.Id})"))}.";
}
