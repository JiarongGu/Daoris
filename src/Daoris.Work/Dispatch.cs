using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    internal static string CallKey(long id) => FormattableString.Invariant($"work/{id}");

    // The fact creating a call identifies its attempt across restart.
    // Only a recorded failure gives it a new key.
    sealed record Call(long Id, string Kind, string? Session = null, string? Text = null, int Notes = 0, bool Retried = false)
    {
        internal bool Replies { get; init; }
        /// <summary>A start's lessons, pinned at the fact that made the call, as its brief is: a lesson recorded later is the next start's.</summary>
        internal string? Lessons { get; init; }
        internal string Key => CallKey(Id);
        internal bool Staffing => Kind is CopiesService.Take or Start or CopiesService.Init or ConfigurationService.Write;
    }

    readonly Dictionary<string, Dispatch> dispatch = [];

    static string Checkout(BoardItem task) => FormattableString.Invariant($"{task.Id}-{task.Claim}");

    // The brief of a task's first start, also read by splits, by dependency analysis and by every reader: the brief, its
    // redirections, what the person said in its writer's session, the fix line and, in a fix, the notes. It is the prefix of
    // every later start, which adds the other notes after it, so the person is not asked again.
    // Plain work also carries each part's reply in order with the changes, one given before the latest change marked as such.
    // The files handed over with it follow, each in its current version, whole.
    public static string StartBrief(BoardItem task) => Directions(task) + Files(task.Materials);

    // The words alone, which a child on the task's line takes before its own; it carries the files as the task's own.
    static string Directions(BoardItem task) =>
        task.Brief + (task.Delivery == "fix" ? FixLine : "")
            + (task.LastApproved is { } text ? $"\n\n[Previously approved result, for reference]\n{text}" : "")
            + BriefNotes(task);

    static string Source(Material file) => $"{file.Name}, version {file.Revision}";

    // Each file under its name, version and who handed it over; its text exactly as given.
    static string Files(IEnumerable<Material> materials) => string.Concat(materials.Select(m =>
        $"\n\n[Material {Source(m)}{(m.From is { } from ? $", from {from}" : "")}]\n{m.Text}\n[End of material {m.Name}]"));

    // A change's words with the versions it brought, as its note settled them, for a session already working.
    static string Directed(Note change) => change.Text + Files(change.Materials ?? []);

    static string BriefNotes(BoardItem task, bool repliesOnly = false)
    {
        var latest = task.Notes.FindIndex(n => n.Action == "redirect");
        return string.Concat(task.Notes.Select((n, at) => (n, at)).Reverse().Where(p => p.n.Action == Replied ||
                !repliesOnly && (p.n.Action == "redirect" || Said(p.n) || task.Delivery == "fix" && p.n.Action is null))
            .Select(p => Render(p.n.Action == Replied && latest >= 0 && p.at > latest && !p.n.Text.EndsWith(Earlier) ? p.n with { Text = p.n.Text + Earlier }
                : p.n.Materials is { Count: > 0 } files ? p.n with { Text = p.n.Text + $"\n[New versions given: {string.Join(", ", files.Select(f => f.Name))}]" } : p.n)));
    }

    internal const string Replied = "reply";
    // What the person said to the task's writer in its session: neither a change of its request nor a steer. A note the person
    // writes on the board stays with the other notes a later start carries.
    internal static bool Said(Note n) => n.Session is not null && n.Author == Person;
    const string Earlier = "\n(This reply was given before the latest change.)";

    // A part's reply as its parent's note: which role at which place, the session that ran it, and what came back; from a
    // repository, only once its change has landed, and with that landing. An answer written under fewer changes than its lead
    // now has is the old request's, whenever its room came back.
    static Note Reply(BoardItem part, BoardItem lead)
    {
        // A correction may have reached the task after the submitted draft was on its way.
        var draft = part.Status == "done" ? part.Draft : null;
        var received = draft?.Materials ?? part.Materials;
        return new(ServicePrefix + Member.Name,
            $"Task {part.Id} ({(part.Direction is { } change ? $"{change.Text} — {change.Author}" : part.Title)}): "
            + To(part.Role, part.Workspace, part.Repository) + (part.LastSession is { } run ? $", run by {run}" : "")
            + (received.IsEmpty ? "" : $", received {string.Join("; ", received.Select(Source))}")
            + (draft is not null ? $", replied:\n{draft.Text}"
                    + (part.Landings.FirstOrDefault() is { State: "landed" } landed
                        ? $"\nLanded on {landed.Line} as {landed.Commit}."
                            + (part.LandedLate || draft.Changes < Board.Changes(lead) ? "\n" + Note.TooLate.Text : "")
                        : "")
                    + (draft.Changes < Board.Changes(lead) ? Earlier : "")
                : $", came back {part.Status}" + (part.Notes.FirstOrDefault(n => n.Text.Length > 0 && !Said(n)) is { } why ? $": {why.Text}" : ".")), Replied);
    }

    // The one writer of a note into a brief; a room cuts an over-long note at a safe point with a mark.
    static string Render(Note n, int room = int.MaxValue)
    {
        var text = $"\n\n[{n.Author}]\n{n.Text}";
        if (text.Length <= room) return text;
        var at = room - Cut.Length;
        if (char.IsHighSurrogate(text[at - 1])) at--;
        return text[..at] + Cut;
    }

    // Only a writer's start carries the draft it revises; its reader reads the corrected result against the request alone.
    const string RevisingLine = "[Use the findings to correct this draft. The next reader sees neither this draft nor these findings."
        + " Hand back the complete result the person asked for. Leave the review history in the task record unless requested.]";

    const string FixLine = "\n\nFix the failed checks below in this checkout, then submit the fix again.";

    // Characters of notes a later start carries: the newest that fit, so a long history cannot crowd out the brief.
    const int NotesBound = 8000;
    const string Cut = "\n[cut: the note goes on]";

    // A start after the first (a session already held the task) sends StartBrief whole, then the other notes with words:
    // not redirections or what StartBrief carries, not Work's own staffing and retry notes. Oldest first, the newest within the bound.
    static string LaterStartBrief(BoardItem task)
    {
        var kept = new List<string>();
        var size = 0;
        var others = task.Notes.Where(n => !string.IsNullOrWhiteSpace(n.Text) && n.Action is not ("redirect" or Replied) && !Said(n)
            && !(task.Revising is not null && n.Author == ServicePrefix + Member.Name && n.Action == "ready")
            && !(task.Delivery == "fix" && n.Action is null)
            && !(n.Author == ServicePrefix + Member.Name && n.Action is null or "staffing")).ToList();
        foreach (var n in others)
        {
            var text = Render(n);
            if (size + text.Length > NotesBound)
            {
                if (kept.Count == 0) kept.Add(Render(n, NotesBound));
                break;
            }
            kept.Add(text);
            size += text.Length;
        }
        var left = others.Count - kept.Count;
        kept.Reverse();
        var revision = task.Revising is { } read
            ? $"\n\n{RevisingLine}\n{read.Text}\n\n[Reader's findings]\n{read.Findings}" : "";
        return StartBrief(task) + revision
            + (left == 0 ? "" : $"\n\n[{left} earlier {(left == 1 ? "note" : "notes")} left out]") + string.Concat(kept);
    }

    // Only Work replays leases and calls. A retry takes its brief from the
    // public task at that point in the record, including intervening notes.
    sealed record Dispatch(CopyLease? Copy = null, bool Fresh = false, bool Automatic = false, string? Builder = null, long Verdict = 0)
    {
        internal ImmutableList<Call> Owed { get; init; } = [];
        // Only an interrupted writer gives a successor a previous session to continue.
        internal string? Previous { get; init; }

        internal Dispatch After(BoardItem task, Message change, long seq, Board board)
        {
            // A retry takes new directions for this job, but keeps the original selection, including an empty one.
            Call StartCall(Call? retry = null) => new(seq, Start, Text: task.LastSession is null ? StartBrief(task) : LaterStartBrief(task), Notes: task.Notes.Count)
                { Lessons = retry is null ? board.Pinned(task) : retry.Lessons };
            if (change.Kind == Retrying)
            {
                var prior = Owed.Single(c => c.Id == change.Re);
                var next = prior.Kind == Start ? StartCall(prior) : prior with { Id = seq, Retried = true };
                return this with { Owed = Owed.Replace(prior, next) };
            }
            return change.Kind switch
            {
                // Every staffing Work starts names its cause; only a claim, which its claimant waits on, names none.
                Staffing => new(Copy, Copy is null, Automatic: change.Text is not null)
                    {
                        Owed = [Copy is not null ? StartCall() : new(seq, task.Unmade ? CopiesService.Init : CopiesService.Take)],
                        Previous = change.Text == "resume" ? change.Body : null,
                    },
                // A repository made for a part is registered before its copy is taken, its folder the one Copies made.
                Made => this with { Owed = [new(seq, ConfigurationService.Write, Text: change.Body)] },
                Enrolled => this with { Owed = [new(seq, CopiesService.Take)] },
                Copied => this with { Copy = JsonSerializer.Deserialize<CopyLease>(change.Body, Wire), Owed = [StartCall()] },
                // Plain work is read by Work's own reading seat, never proved.
                Checking => new(Copy, Builder: change.Body) { Owed = task.Plain ? [] : [new(seq, DeliveryService.Prove)] },
                DeliveryService.Finished => this with { Verdict = seq, Owed = [] },
                Returning => new(Copy) { Owed = [new(seq, CopiesService.Return)] },
                Returned => new(),
                Claimed or Released => new(Copy),
                DeliveryService.Cancelled when change.Text == "unsent" => new(Copy),
                Noted when task.Notes[0].Stops => this with { Owed = Owed.RemoveAll(c => c.Session is not null) },
                Offered => this with { Owed = Owed.Add(new(seq, change.Text is null ? Stop : Say, change.Body, change.Text) { Replies = change.Re is not null }) },
                Cleared => this with { Owed = Owed.RemoveAll(c => c.Id == change.Re) },
                _ => this,
            };
        }
    }
}
