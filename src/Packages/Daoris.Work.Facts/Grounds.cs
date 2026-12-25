using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Delivery;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

/// <summary>Words a session is given, with whose they are and where the record keeps them. Work's own headings and marks name no source.</summary>
public sealed record Statement(string Text, Source? Source = null)
{
    /// <summary>The files these words name, by where each is in the reader's own folder. They are given with the words.</summary>
    public IReadOnlyList<KeptFile> Files { get; init; } = [];
}

/// <summary>What a session works or judges from, as one ordered list. The text it reads, the files it is given and the account of where each part came
/// from are all made from that list, so none can hold what the others do not.
/// Everyone on a task is given the same <see cref="Request"/>: what was asked and by whom, every word the person has said on it since with the
/// question it answered, each change, what came back from those it was handed to, and its files. What its writers keep for one another, their notes,
/// a hand-over, the draft in hand and the findings on it, is a writer's alone (<see cref="Start"/>): a reader judges by the request, and a part on this
/// task's line serves the request, never by what its author was told or told itself. What others gave the writers (<see cref="Evidence"/>) goes to both,
/// as those others gave it.</summary>
public sealed partial record Grounds(ImmutableList<Statement> Statements)
{
    public string Text => string.Concat(Statements.Select(s => s.Text));

    /// <summary>The account sent beside the text (<see cref="Source"/>), in its order.</summary>
    public string Sources => JsonSerializer.Serialize(Statements.Select(s => s.Source).OfType<Source>(), JsonSerializerOptions.Web);

    /// <summary>The files the text names, as a start or a message carries them.</summary>
    public string? Files => KeptFile.Write(Statements.SelectMany(s => s.Files));

    internal Grounds Then(IEnumerable<Statement> more) => new(Statements.AddRange(more));

    /// <summary>What everyone on the task is given.</summary>
    public static Grounds Request(BoardItem task) => new([.. Asked(task), .. task.Materials.Select(File)]);

    /// <summary>What a writer owes now: the request and, in a fix, what failed, whole. Only this decides which repositories the work may touch;
    /// a note between writers never widens it.</summary>
    public static Grounds Assignment(BoardItem task) => Request(task).Then(Fix(task));

    /// <summary>A writer's start: its assignment, what the last session left behind, the draft it is to correct with the findings on it, what was
    /// already done for it and given to it, what others left for it, and what it is still owed.</summary>
    public static Grounds Start(BoardItem task, Board board) =>
        Assignment(task).Then([.. TakingOver(task), .. Room(task, board), .. Before(task), .. Revision(task), .. Acts(task, board.Unaccounted(task)), .. Learned(task, board), .. StillOpen(task, board), .. Notes(task),
            new(StillOut(task, board))]);

    // The account of what was done already holds a short result whole.
    static Statement[] Learned(BoardItem task, Board board) => Evidence.Account(
        "What colleagues, helpers and tools gave the writers before you, as the record has it. Ask again only for what it leaves open."
        + " A colleague named with a session there can be asked on by it, and still knows the rest.",
        board.Unheard(task).SelectMany(t => t.Evidence.Where(e => !t.Acts.Any(a => a.Act == e.Act && a.Session == e.Session && a.Said == e.Text))), task);

    // What the writers before asked or started and never heard back on. An answer to the same words since settles it.
    static IEnumerable<Statement> StillOpen(BoardItem task, Board board)
    {
        var asked = board.Unheard(task).SelectMany(t => t.Evidence).Where(e => e.Tool is null).ToArray();
        var lines = asked.Where(e => e.Open).Select(e => e.Wants).Except(asked.Where(e => !e.Open).Select(e => e.Wants)).ToArray();
        if (lines.Length > 0) yield return Under("Asked before you, with no answer yet. Nothing more will come of it. Ask again if you still need it",
            string.Join("\n", lines.Select(line => $"- {line}")), new("asked", Author, task.Id));
    }

    /// <summary>What the sessions before this writer did, by what the record proves of each.</summary>
    internal static IEnumerable<Statement> Acts(BoardItem task, IEnumerable<(BoardItem, TaskAct)> acts) =>
        TaskAct.Account(acts, task.Id) is { } account ? [Under("What was already done for this, by the record", account, new("acts", Author, task.Id))] : [];

    /// <summary>The request a part on this task's line serves, as it stood at the split and closed off before the part's own words, whose author is
    /// another. What came back to the lead stays the lead's to pass on. The part carries the files it was given as its own.</summary>
    internal static ImmutableList<Statement> Within(BoardItem lead) =>
        [new($"[Task {lead.Id}, which this task is part of]\n"), .. Asked(lead, within: true), new($"\n[End of task {lead.Id}]\n\n")];

    /// <summary>A change's words with the versions it brought, for a session already at work, which reads them under their author.</summary>
    internal static Statement Live(Note change) => new(change.Text + Material.Render(change.Materials ?? [])) { Files = Of(change.Materials ?? []) };

    internal const string Apart = "\n\n";

    static KeptFile[] Of(IEnumerable<Material> materials) => [.. materials.Select(m => m.File).OfType<KeptFile>()];

    internal static Statement Under(string heading, string text, Source source, IReadOnlyList<KeptFile>? files = null) =>
        new($"\n\n[{heading}]\n{text}", source) { Files = files ?? [] };

    static IEnumerable<Statement> Asked(BoardItem task, bool within = false)
    {
        foreach (var statement in task.Serves) yield return statement;
        var from = task.From ?? Author;
        // A request of the person's, or of Work's own, stands bare where it stands alone. An agent's names its author, and so does any beside another's.
        var named = within || !task.Serves.IsEmpty || from is not (Person or Author);
        yield return new((named ? $"[{from}]\n" : "") + task.Brief, new("request", from, task.Id));
        if (!within && task.LastApproved is { } approved)
            yield return Under($"{(task.Part ? "The answer given before this change" : "Previously approved result")} by {SessionPrefix}{approved.Writer}, for reference",
                approved.Whole, new("approved", SessionPrefix + approved.Writer, task.Id), approved.Files);
        foreach (var note in task.Notes.Reverse())
            if (note.Directs) foreach (var statement in Words(note, task)) yield return statement;
            else if (!within && Newest(task, note)) yield return Back(task, note);
    }

    /// <summary>What was said or changed on a request, after the question it answered.</summary>
    internal static IEnumerable<Statement> Words(Note note, BoardItem task)
    {
        if (note.Answers is { Session: var asker } asked)
            yield return Under($"{SessionPrefix}{asker}, to the person", asked.Text, new("question", SessionPrefix + asker, SessionPrefix + asker));
        // Kept in the session it was said in, or on the task.
        yield return Under(note.Author, note.Materials is { Count: > 0 } files
            ? $"{note.Text}\n[New versions given: {string.Join(", ", files.Select(f => f.Name))}]" : note.Text,
            new(note.Action is null ? "said" : "change", note.Author, note.Session is { } session ? SessionPrefix + session : task.Id));
    }

    /// <summary>The same statements with these words in place of those, where they are among them.</summary>
    internal static ImmutableList<Statement> Instead(ImmutableList<Statement> statements, Statement[] was, Statement[] now)
    {
        var at = Enumerable.Range(0, statements.Count).FirstOrDefault(i => statements.Skip(i).Take(was.Length).SequenceEqual(was), -1);
        return at < 0 ? statements : statements.RemoveRange(at, was.Length).InsertRange(at, now);
    }

    /// <summary>What a task brings back, as a note for whoever waited for it: which role at which place, the session that ran it, and what came back; from a
    /// repository, only once its change has landed, and with that landing, or with the branch that keeps its commits. An answer to words the
    /// lead gave before its own latest change is the old request's, whenever it came back.</summary>
    public static Note Reply(BoardItem done, BoardItem? to)
    {
        // A correction may have reached the task after the submitted draft was on its way.
        var draft = done.Status == "done" ? done.Draft : null;
        var received = draft?.Materials ?? done.Materials;
        return new(Author,
            $"Task {done.Id} ({(done.Direction is { } change ? $"{change.Text} — {change.Author}" : done.Title)}): "
            + To(done) + (done.LastSession is { } run ? $", run by {run}" : "")
            + (received.IsEmpty ? "" : $", received {string.Join("; ", received.Select(m => m.Label))}")
            + (draft is not null ? $", replied:\n{draft.Whole}" : $", came back {done.Status}"
                + (done.Status == "done" ? "." : Why(done) is { } why ? $": {why}" : "."))
            + (done.Status == "done" && done.Landings.FirstOrDefault() is { State: "landed" } landed ? $"\nLanded on {landed.Line} as {landed.Commit}." : "")
            + (done.Unlanded is { } branch ? done.Within && draft is not null ? $"\nIts commits are on branch {branch}. Merge what you keep into yours."
                : $"\nIts commits stay on branch {branch}." : "")
            + (Board.Outdated(done) || to is not null && done.Parent == to.Id && to.Direction is { } latest && latest.At > done.Asked ? Earlier : ""),
            done.Status == "done" ? Replied : Unanswered) { Task = done.Id, Session = done.LastSession, Files = draft?.Files };
    }

    /// <summary>Where whoever reads a result next finds the files handed back with it: the room they were made in is gone or not theirs.</summary>
    internal static string Handed(IReadOnlyList<KeptFile>? files) => Listed("Files handed back with it", files?.Select(f => (f.Name, f.Place)));

    internal static string Listed(string what, IEnumerable<(string Name, string Place)>? files) => files?.ToArray() is not { Length: > 0 } named ? ""
        : $"\n\n[{what}. Open them at these paths.]\n" + string.Join("\n", named.Select(f => $"- {f.Name}: {f.Place}"));

    // Why a task came back without an answer: the newest words about it that are neither part of what it was asked nor Work's word that it stood still.
    static string? Why(BoardItem task) => task.Notes.FirstOrDefault(n => !n.Directs && n.Action != Telling && (n.Text.Length > 0 || n.Action == "stop"))
        is { } note ? note.Text.Length > 0 ? note.Text : $"stopped by {(note.Author == Person ? "the person" : note.Author)}." : null;

    // What its writer is still owed, for the writer alone: a reader and a check judge what has come back.
    internal static string StillOut(BoardItem task, Board board) => task.WaitingFor.IsEmpty ? "" : "\n\n[Still out]\n"
        + Out(task.WaitingFor.Select(id => board[id]))
        + "\nEach comes back to you by itself. Where a change touches one you handed out, send it on with redirect, and stop one that is no longer needed, if you have the tools."
        + " When you have done what you can without them, call hand_back with what you have so far and what is left: whoever goes on with this starts from those words.";

    internal static string Out(IEnumerable<BoardItem> tasks) =>
        string.Join("\n", tasks.Select(t => $"Task {t.Id} ({t.Title}): {To(t)}, {t.DisplayState}."));

    // The role a task was handed to, and where.
    internal static string To(BoardItem task) => To(task.Role, task.Workspace, task.Repository, task.Room) + (task.Companion is { } who ? $", companion {who}" : "");
    internal static string To(string role, string? workspace, string? repository, string? room) => role + (repository is null or "" ? "" : $" of {repository}")
        + (room is null ? workspace is null ? "" : $" in {workspace}" : $" in room {room}" + (workspace is null ? "" : $" of {workspace}"));

    /// <summary>What a part or a needed task brought back, by the session that ran it.</summary>
    internal static Statement Back(BoardItem task, Note reply) => Under(reply.Author, Dated(task, reply),
        new(reply.Action!, reply.Session is { } run ? SessionPrefix + run : reply.Author, reply.Task ?? task.Id), reply.Files);

    /// <summary>What came back from each part or needed task, its newest return alone: an answer sent on again is replaced by the next.</summary>
    internal static bool Newest(BoardItem task, Note n) => n.Action is Replied or Unanswered
        && ReferenceEquals(n, task.Notes.Find(later => later.Action is Replied or Unanswered && later.Task == n.Task));

    static string Dated(BoardItem task, Note reply) => (task.Direction is { } change && change.At > reply.At
            || task.Corrections.Any(c => c.At > reply.At && c.Answers.Contains(reply.Task!)))
        && !reply.Text.EndsWith(Earlier, StringComparison.Ordinal) ? reply.Text + Earlier : reply.Text;

    static Statement File(Material file) => new(Material.Render([file]), new("material", file.From ?? Author, file.Name)) { Files = Of([file]) };

    static IEnumerable<Statement> Fix(BoardItem task) => task.Delivery != "fix" ? [] : [new(FixLine),
        .. task.Notes.Reverse().Where(n => n.Author == DeliveryProtocol.Author).Select(n => Under(n.Author, n.Text, new("findings", n.Author, task.Id)))];

    // Work's own word to somebody who was given what another had begun. What that one left follows under its own headings.
    static IEnumerable<Statement> TakingOver(BoardItem task)
    {
        if (task.Relieved is not { } before) yield break;
        yield return new($"\n\n[Taking over]\nUntil now {before.As} had this, in {SessionPrefix}{before.Session}. {(before.By == Person ? "The person" : before.By)} gave it to you."
            + " Go on from where it stands: look at what is in this folder first, keep what is settled, and do not redo what is done."
            + " What was asked, said and brought back so far stands here, and the result still goes to whoever asked for it.");
    }

    // Its words as it stopped to wait, the branch of commits that did not land, or the landing the change goes on from.
    static IEnumerable<Statement> Before(BoardItem task)
    {
        if (task.Left is { Text.Length: > 0 } words) yield return Under("Where the last session left off", words.Text, new("left", words.Author, task.Id), words.Files);
        if (task.Unlanded is { } branch)
            yield return Under("The branch with the commits made before this change", branch, new("branch", SessionPrefix + task.LastSession, branch));
        if (task.Landings.FirstOrDefault(l => l.State == "landed") is { } landed)
            yield return Under("Landed before this change", $"{landed.Commit} on {landed.Line}", new("landed", DeliveryProtocol.Author, landed.Commit ?? task.Id));
    }

    // The last draft nobody approved, with what its reader found or why there was no reading. One written before the latest change says so.
    static IEnumerable<Statement> Revision(BoardItem task)
    {
        if (task.Revising is not { } draft) yield break;
        var read = draft is { Verdict: not null, Findings.Length: > 0 };
        yield return new($"\n\n[{(Board.Outgrown(task, draft) ? EarlierLine : read ? FindingsLine : UnreadLine)}{RevisingLine}]\n{draft.Whole}",
            new("draft", SessionPrefix + draft.Writer, task.Id)) { Files = draft.Files ?? [] };
        if (draft.Findings is { Length: > 0 } findings)
            yield return Under(read ? "Reader's findings" : "Why it was not read", findings,
                new("findings", draft.Reader is { } reader ? SessionPrefix + reader : Author, task.Id));
    }

    // What others left for this writer: a colleague's note, and why the last attempt came back. Oldest first, the newest within the bound; one line
    // counts the rest, and only a newest note over the whole bound is cut. Never what stands above, nor how Work itself staffed or watched the task.
    static IEnumerable<Statement> Notes(BoardItem task)
    {
        var left = task.Notes.Where(n => !string.IsNullOrWhiteSpace(n.Text) && !n.Directs && n.Action is not (Replied or Unanswered)
            && !ReferenceEquals(n, task.Left) && n.Author switch
            {
                // A draft in hand carries its own findings, so only why a later attempt came back is left to say.
                Author => n.Action == Freed && task.LastSession is not null && n.At > (task.Revising?.At ?? 0),
                DeliveryProtocol.Author => task.Delivery != "fix",
                _ => true,
            }).Select(n => Under(n.Author, n.Text, new("note", n.Author, task.Id), n.Files)).ToArray();
        if (left.Length == 0) return [];
        var size = 0;
        var kept = left.TakeWhile(n => (size += n.Text.Length) <= NotesBound).Reverse().ToArray();
        if (kept.Length == 0) kept = [left[0] with { Text = Cut(left[0].Text) }];
        var older = left.Length - kept.Length;
        return older == 0 ? kept : [new($"\n\n[{older} earlier {(older == 1 ? "note" : "notes")} left out]"), .. kept];
    }

    internal static string Cut(string text) => text.Length <= NotesBound ? text : text.Start(NotesBound - CutMark.Length) + CutMark;

    internal const string Earlier = "\n(It answers what was asked before the latest change.)";

    const string FixLine = "\n\nFix the failed checks below in this checkout, then submit the fix again.";

    // Only a writer's start carries the draft it revises; its reader reads the corrected result against the request alone.
    const string FindingsLine = "Use the findings to correct this draft.",
        UnreadLine = "Go on from this draft, which nobody has approved yet.",
        EarlierLine = "This draft was handed back before the latest change. Bring it to the request as it now stands.",
        RevisingLine = " The next reader sees neither this draft nor these findings."
        + " Hand back the complete result the person asked for. Leave the review history in the task record unless requested.";

    // Characters of notes a start carries: the newest that fit, so a long history cannot crowd out the request.
    internal const int NotesBound = 8000;
    internal const string CutMark = "\n[cut: the note goes on]";
}
