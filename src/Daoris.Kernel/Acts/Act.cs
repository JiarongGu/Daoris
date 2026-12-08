namespace Daoris.Kernel;

/// <summary>The simple commands a `run` lowers to, each a raw argv, with the directory they are read from (none where the ask says none, which a relative place is then never placed from) and the work area's root (none where its
/// links cannot be followed), both as resolved when asked. Words stay as written: what one names on disk is resolved at each evaluation (<see cref="Resolution"/>), never kept.</summary>
public sealed record ActCommand(IReadOnlyList<IReadOnlyList<string>> Parts, string? Cwd = null, string? Root = null)
{
    public IReadOnlyList<IReadOnlyList<string>> Parts { get; } = [.. Parts.Select(argv => (IReadOnlyList<string>)[.. argv])];   // copied, each argv too, so a caller's later change never reaches a held act
}

/// <summary>The operation one actor asks, as data (D412): its kind (`run`, `land`, `ask.part`, a held act), who asks (role, actor and session), the policy place it is decided at, for a `run` its command (none: the act is
/// opaque and matches no rule) and for a `land` its paths. Immutable and free of closures, so it can be recorded, shared and tested by tables; only Access matches it.</summary>
public sealed record Act(string Kind, string? Role, string Actor, string Place, string? Session = null)
{
    public const string Run = "run", Land = "land", Part = "ask.part", Any = "*";

    public ActCommand? Command { get; init; }
    public IReadOnlyList<string>? Paths { get; init => field = value is null ? null : [.. value]; }   // copied, as the command's parts are

    public static Act Of(string kind, string place, string actor, string? role = null, IReadOnlyList<string>? paths = null, string? session = null) => new(kind, role, actor, place, session) { Paths = paths };

    public static Act Running(string role, string place, string actor, IReadOnlyList<IReadOnlyList<string>> parts, string? session = null, string? cwd = null, string? root = null) =>
        new(Run, role, actor, place, session) { Command = new ActCommand(parts, cwd, root) };
}

/// <summary>What a work area says of a word (the kernel's port, filled where the copies are reachable): the place the word names inside the area as its path from the root with `/`, none where it names no such place. The root itself
/// is a place only where <paramref name="rootCounts"/> (a search tool's own folder). Read afresh each time, so a link changed since the ask is seen.</summary>
public interface IWorkArea
{
    string? Inside(string word, string? cwd, string? root, bool rootCounts);
}

/// <summary>One evaluation's resolution of an act's words through the work area: each word is asked once and kept for this evaluation only, so every rule sees the same answer and none is kept past it. Where no area is known, no word names a place.</summary>
public sealed class Resolution(ActCommand? command, IWorkArea? area)
{
    readonly Dictionary<(string, bool), string?> asked = [];

    /// <summary>The place the word names, asked of the area once in this evaluation.</summary>
    public string? Inside(string word, bool rootCounts)
    {
        if (area is null) return null;
        if (!asked.TryGetValue((word, rootCounts), out var inside)) asked[(word, rootCounts)] = inside = area.Inside(word, command?.Cwd, command?.Root, rootCounts);
        return inside;
    }
}
