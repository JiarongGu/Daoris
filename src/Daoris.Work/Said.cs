using System.Collections.Immutable;
using System.Globalization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

/// <summary>What the person said where no task keeps it: in a conversation opened directly, or to a helper or a colleague of one. Each is an entry of its
/// place's history (note 150), read from the session's own facts. What the person says to a task's writer is on that task (<see cref="Board.Take"/>).
/// How any of these words stand since, on a task or beside one, is kept here.</summary>
sealed class Said
{
    sealed class Talk(SessionFact.Requested start, string root)
    {
        internal readonly string Root = root;
        internal readonly SessionFact.Requested Start = start;
        /// <summary>The words it was opened with, until the session gives them their number.</summary>
        internal TaskHistory? Opening;

        internal TaskHistory Entry(Stored row, (string Words, ImmutableList<Material> Files) given, string? seat = null, LastSaid? answers = null) =>
            new(row.Seq, row.At, Start.Place.Repository ?? "", "", "", row.Message.Kind, "said", null, Person, Start.Session,
                new Note(Person, given.Words, Seat: seat) { Answers = answers, Materials = given.Files.IsEmpty ? null : given.Files }, null, null, null, null)
            {
                Workspace = Start.Place.Workspace, Room = Start.Place.Room, Role = Start.Role, Seat = seat,
                Conversation = Root == Start.Session ? null : Root,
                Folder = Start.Own || Start.Place.Repository is not null ? null : Start.Folder,
            };
    }

    readonly Dictionary<string, Talk> talks = [];
    readonly Dictionary<(string Session, int Entry), TaskHistory> lines = [];
    // The same words to several of one chat are one thing the person said. The first of them to have the words stands for all.
    readonly HashSet<long> shared = [];
    // What became of an entry's words, by its place in the record.
    readonly Dictionary<long, (string State, long? By)> ends = [];

    /// <summary>The entry a session's fact makes: the board's, where a task has the words, or one of these.</summary>
    internal TaskHistory? Hear(SessionFact fact, Stored row, Board board, TaskHistory? task)
    {
        if (fact is SessionFact.Requested start)
        {
            // A session under a lease is a task's, and so is whoever helps there.
            var root = start.Parent is { } parent ? talks.GetValueOrDefault(parent.Session)?.Root : start.Lease is null ? start.Circle ?? start.Session : null;
            if (root is null) return null;
            var opened = talks[start.Session] = new(start, root);
            if (start.From != Person || start.Round is { } round && !shared.Add(round)) return null;
            // Said another way in a conversation of its own, the first words stay where they were and tell of the others.
            if (start.Origin is { Instead: { } instead } origin) End((origin.Session, instead), "reworded", row.Seq);
            return opened.Opening = opened.Entry(row, Material.Read(start.Brief, start.Files)) with { Conversation = start.Origin is { Alone: false } from ? from.Session : null };
        }
        var talk = talks.GetValueOrDefault(fact.Session);
        switch (fact)
        {
            // The opening words again: as the brief, or as a message after the lines taken along from another conversation.
            case SessionFact.Entered { Entry: { Kind: Entry.Brief or Entry.Message } first } when talk?.Opening is { } opening
                && (first.Kind == Entry.Brief || talk.Start.Origin is not null):
                talk.Opening = null;
                lines[(fact.Session, first.N)] = opening;
                return null;
            case SessionFact.Entered { Entry: { Kind: Entry.Message, Round: { } round } } when !shared.Add(round):
                return null;
            case SessionFact.Entered { Entry: { Kind: Entry.Message, From: Person } said } when task is not null || talk is not null:
                return lines[(fact.Session, said.N)] = task ?? talk!.Entry(row, Material.Read(said.Text, said.Files), said.Seat, board.Answered(fact.Session, said.N));
            // Changed or taken back while they waited: no agent was ever given the first words.
            case SessionFact.Revised change when lines.TryGetValue((fact.Session, change.Entry), out var was) && (task is not null || talk is not null):
                End((fact.Session, change.Entry), "replaced", row.Seq);
                return lines[(fact.Session, change.Entry)] = task ?? talk!.Entry(row,
                    Material.Read(change.Text, Heard.Files(was.Note!)), was.Seat, was.Note!.Answers);
            case SessionFact.Unsaid gone:
                End((fact.Session, gone.Entry), "withdrawn");
                return null;
            default: return task;
        }
    }

    void End((string, int) line, string state, long? by = null)
    {
        if (lines.TryGetValue(line, out var was)) ends[was.Seq] = (state, by);
    }

    /// <summary>The words as they stand now, whatever their age.</summary>
    internal TaskHistory AsItStands(TaskHistory words) => !ends.TryGetValue(words.Seq, out var end) ? words
        : words with { State = end.State, EndedBy = end.By?.ToString(CultureInfo.InvariantCulture) };
}
