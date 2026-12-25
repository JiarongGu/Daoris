using System.Collections.Immutable;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

/// <summary>A file that was handed on, and the one that stands in its place now, or none.</summary>
sealed record Swap(Material Was, Material? Now);

/// <summary>What the person changed or took back after a task had been given it (note 150): the words, where the task's request holds them, the files it
/// had, and the tasks whose answers it has that went by either. It is read from the session's own fact. <paramref name="Session"/> and
/// <paramref name="Entry"/> name the message, which can change more than once.</summary>
sealed record Correction(long At, string Session, int Entry)
{
    internal Note? Was { get; init; }
    internal Note? Now { get; init; }
    internal ImmutableList<Swap> Files { get; init; } = [];
    internal ImmutableList<string> Answers { get; init; } = [];
    /// <summary>The message waits in the conversation of whoever this is told to, who reads there what became of it.</summary>
    internal bool Here { get; init; }

    /// <summary>These as one session is told of them: each message once, from what it was last given to what stands now. What came back to where it was is
    /// no news, nor is a message of its own conversation that nothing else it has rests on.</summary>
    internal static Correction[] Told(IEnumerable<Correction> since, string? to) => [.. since.GroupBy(c => (c.Session, c.Entry)).Select(message =>
    {
        var (first, last) = (message.First(), message.Last());
        var files = message.SelectMany(c => c.Files).Aggregate(ImmutableList<Swap>.Empty, (all, swap) =>
            all.FindIndex(s => s.Now is { } now && now.Same(swap.Was)) is >= 0 and var at ? all.SetItem(at, all[at] with { Now = swap.Now }) : all.Add(swap));
        var (given, back) = (first.Was is not null || !files.IsEmpty, first.Was?.Text == last.Now?.Text);
        files = files.RemoveAll(s => s.Now?.Same(s.Was) == true);
        return last with
        {
            Was = back ? null : first.Was, Now = back ? null : last.Now, Files = files,
            Answers = given && back && files.IsEmpty ? [] : [.. message.SelectMany(c => c.Answers).Distinct()],
            Here = first.Session == to,
        };
    }).Where(c => !c.Answers.IsEmpty || !c.Here && (c.Was is not null || !c.Files.IsEmpty))];
}

public sealed partial class Board
{
    // What the person said and gave in each conversation opened directly, as it stands. A task keeps its own.
    readonly Dictionary<string, Heard> talks = [];

    internal Heard HeardIn(string conversation) => talks.GetValueOrDefault(conversation, Work.Heard.Nothing);

    void Converse(SessionFact fact)
    {
        static Note Says(string session, int entry = 0) => new(Person, "") { Session = session, Entry = entry };
        if (fact is SessionFact.Requested { Parent: null, Lease: null } start)
            talks[start.Session] = start.From == Person ? Work.Heard.Nothing.Say(Says(start.Session), start.Brief, start.Files) : Work.Heard.Nothing;
        else if (!talks.TryGetValue(fact.Session, out var heard)) return;
        else if (fact is SessionFact.Entered { Entry: { Kind: Entry.Message, From: Person } said }) talks[fact.Session] = heard.Say(Says(fact.Session, said.N), said.Text, said.Files);
        // The words it was opened with come again, as a message after the lines it takes along.
        else if (fact is SessionFact.Branched) talks[fact.Session] = Work.Heard.Nothing;
    }

    /// <summary>The person changed or took back a message that waited. Whatever was given its words or its files goes by what stands now, wherever it
    /// works, and says from when. Gives the task that keeps the message, or none where a conversation does.</summary>
    Step Correct(SessionFact fact, long version)
    {
        // Their writer can have been stopped since: words wait in its session until a turn takes them.
        var kept = All.FirstOrDefault(t => t.Heard.Named(fact) is not null);
        var before = kept?.Heard ?? HeardIn(fact.Session);
        if (before.Named(fact) is not { } was) return default;
        var after = before.After(fact);
        var now = after.Named(fact);
        if (kept is null) talks[fact.Session] = after;
        var gone = (was.Materials ?? []).Where(f => !after.Gives(f)).Select(f => new Swap(f, after.Materials.Find(m => m.Name == f.Name))).ToArray();
        Statement[] Words(Note? note) => note is null ? [] : [.. Grounds.Words(note, kept!)];
        // A kept file is one gift, wherever it went. The same text can have come from someone else, so only what was handed out from here is meant.
        bool From(BoardItem task) => kept is null ? ConversationOf(task) == fact.Session : Lineage(task).Any(t => t.Id == kept.Id);

        // A writer that has the message waiting in its own conversation reads there what became of it.
        var (stale, waits) = (new Queue<string>(), kept is not null && Holding(fact.Session) == kept ? kept.Id : null);
        var here = new Correction(version, fact.Session, was.Entry);
        foreach (var id in items.Keys.ToArray())
        {
            var (task, own) = (items[id], id == kept?.Id);
            // A part on its line serves the request as it stood when it was handed out, which can hold these words.
            var serves = kept is null ? task.Serves : Grounds.Instead(task.Serves, Words(was), Words(now));
            var worded = own || !ReferenceEquals(serves, task.Serves);
            var files = gone.Where(g => own || g.Was.File is not null || From(task))
                .Select(g => (Gone: g, Held: task.Materials.Find(g.Was.Same))).Where(g => g.Held is not null)
                // It is called by its number there, unless the task counts its versions apart.
                .Select(g => new Swap(g.Held!, g.Gone.Now is { } next && g.Held!.Revision != g.Gone.Was.Revision ? next with { Revision = g.Held.Revision + 1 } : g.Gone.Now))
                .ToImmutableList();
            if (!worded && files.IsEmpty) continue;
            var change = new Correction(version, fact.Session, was.Entry) { Was = worded ? was : null, Now = worded ? now : null, Files = files };
            if (id == waits) here = change;
            var next = task with { Serves = serves, Corrections = id == waits ? task.Corrections : task.Corrections.Add(change) };
            Update(own ? Reads(next, after) : files.IsEmpty ? next : next with { Materials = next.Heard.Materials }, version);
            if (task.Answered) stale.Enqueue(id);
        }
        // An answer given before this rests on what stood then, and so does one given with that answer.
        while (stale.TryDequeue(out var answered))
            foreach (var id in items.Keys.ToArray())
            {
                var task = items[id];
                if (!task.Notes.Any(n => n.Action == Replied && n.Task == answered && Grounds.Newest(task, n))) continue;
                var at = task.Corrections.FindIndex(c => c.At == version);
                if (at < 0 && task.Answered) stale.Enqueue(id);
                Update(task with
                {
                    Corrections = at < 0 ? task.Corrections.Add((id == waits ? here : new(version, fact.Session, was.Entry)) with { Answers = [answered] })
                        : task.Corrections.SetItem(at, task.Corrections[at] with { Answers = task.Corrections[at].Answers.Add(answered) }),
                }, version);
            }
        return kept is null ? default : new(kept, items[kept.Id]);
    }

    /// <summary>It answered from words, a file or another's answer that the person has changed or taken back since.</summary>
    internal static bool Outdated(BoardItem task) => task.Draft is { } draft && task.Corrections.Any(c => c.At > draft.At);
}

public sealed partial record Grounds
{
    /// <summary>What the person changed or took back since these were given on, by what stands now. A file goes to whoever had the one it replaces.</summary>
    internal static IEnumerable<Statement> Corrected(Correction[] since, BoardItem task, Board board, bool leads)
    {
        if (since.Length == 0) yield break;
        yield return new(since.Any(c => !c.Here && (c.Was is not null || !c.Files.IsEmpty))
            ? "The person has changed something this work was given to go by. Go by what stands now, and bring what is already done in line with it."
            : "The person has changed something that an answer you have went by.");
        foreach (var change in since)
        {
            if (change.Was is { } was)
            {
                yield return Under(change.Now is null ? "The person took this back" : "The person changed this", was.Text,
                    new(change.Now is null ? "withdrawn" : "replaced", was.Author, SessionPrefix + change.Session));
                if (change is { Here: false, Now: { } now }) yield return Under(now.Author, now.Text, new("said", now.Author, SessionPrefix + change.Session));
            }
            foreach (var (gone, stands) in change.Files)
                if (stands is null || change.Here)
                    yield return new($"\n\n[{gone.Label}, no longer stands{(stands is null ? ", and nothing takes its place" : "")}]"
                        + (change.Here ? "" : "\nA copy that was given out can still be in the folder."), new("withdrawn", gone.From ?? Author, gone.Name));
                else
                {
                    yield return new($"\n\n[{gone.Label}, no longer stands. This does]");
                    yield return File(stands);
                }
        }
        string[] answers = [.. since.SelectMany(c => c.Answers).Distinct()];
        if (answers.Length == 0) yield break;
        yield return new("\n\n[Answers from before the change]\n" + string.Join("\n", answers.Select(id => $"Task {id} ({board[id].Title}) answered from what stood before."))
            + "\nJudge whether what they say still holds." + (leads ? " One you send on with redirect, if you have the tool, goes by what stands now." : ""), new("answers", Author, task.Id));
    }
}
