using System.Collections.Immutable;
using Daoris.Runtime;

namespace Daoris.Work;

/// <summary>What the person said to whoever works on something and the files that came with it, as they stand now. Words changed while they waited read as
/// changed, in their place. Words taken back are gone and their files with them: a file is again the version before, and a later one keeps the number it
/// was given under. A task and a conversation are both read this way, so nobody goes on from words no agent was given. What was said first stays in the
/// record (<see cref="Said"/>).</summary>
sealed record Heard(ImmutableList<Material> Opening, ImmutableList<Note> Notes)
{
    internal static Heard Nothing { get; } = new([], []);

    /// <summary>What the person has corrected where these files came from (<see cref="Correction"/>).</summary>
    internal ImmutableList<Correction> Corrections { get; init; } = [];

    internal ImmutableList<Material> Materials => Held(Notes);

    // Each in the order it came: a file given takes the place of the one of its name, and one corrected at its source that of the very file it was.
    ImmutableList<Material> Held(IEnumerable<Note> newestFirst) =>
        newestFirst.Reverse().Select(n => (n.At, Files: (n.Materials ?? []).Select(f => new Swap(f, f)), Given: true))
            .Concat(Corrections.Select(c => (c.At, Files: c.Files.AsEnumerable(), Given: false))).OrderBy(c => c.At)
            .SelectMany(c => c.Files.Select(f => (f.Was, f.Now, c.Given)))
            .Aggregate(Opening, (held, file) => held.FindIndex(h => file.Given ? h.Name == file.Was.Name : h.Same(file.Was)) is >= 0 and var at
                ? file.Now is { } now ? held.SetItem(at, now) : held.RemoveAt(at) : file.Given ? held.Add(file.Was) : held);

    /// <summary>Somebody still gives this very file, whether or not another has taken its place.</summary>
    internal bool Gives(Material file) => Opening.Concat(Notes.SelectMany(n => n.Materials ?? [])).Any(file.Same);

    internal Heard Say(Note note, string text, IReadOnlyList<KeptFile>? files) => this with { Notes = Notes.Insert(0, Read(note, text, files, Materials)) };

    /// <summary>The words a change or a taking back names, or null for any other fact and where they are not among these.</summary>
    internal Note? Named(SessionFact fact)
    {
        int? entry = fact switch { SessionFact.Revised change => change.Entry, SessionFact.Unsaid gone => gone.Entry, _ => null };
        return entry is null ? null : Notes.Find(n => n.Entry == entry && n.Session == fact.Session);
    }

    /// <summary>These once those words are as the fact leaves them.</summary>
    internal Heard After(SessionFact fact)
    {
        if (Named(fact) is not { } was) return this;
        var at = Notes.IndexOf(was);
        return this with { Notes = fact is SessionFact.Revised change
            ? Notes.SetItem(at, Read(was, change.Text, Files(was), Held(Notes.Skip(at + 1)))) : Notes.RemoveAt(at) };
    }

    /// <summary>The files that went along with these words, which a change of the words keeps.</summary>
    internal static KeptFile[] Files(Note note) => [.. note.Materials?.Select(m => m.File).OfType<KeptFile>() ?? []];

    static Note Read(Note note, string text, IReadOnlyList<KeptFile>? files, ImmutableList<Material> held)
    {
        var (words, given) = Material.Read(text, files);
        return note with { Text = words, Materials = given.IsEmpty ? null : Board.Versions(Material.Replaced(held, given, note.Author), given) };
    }
}
