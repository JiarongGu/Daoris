using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Records;
using Daoris.Runtime;
using static Daoris.Work.WorkService;

namespace Daoris.Work;

/// <summary>A seat names the channel of a root note (note 53), never another author.</summary>
public sealed record Note(string Author, string Text, string? Action = null, string? Seat = null)
{
    /// <summary>The writer's session the person said this in, as an ordinary message there, rather than on the board.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Session { get; init; }
    /// <summary>New versions of the request's files a change brings, each replacing the one of its name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableList<Material>? Materials { get; init; }
    internal bool Stops => Action is "stop" or "pause";
    internal static readonly Note TooLate = new("service:work",
        "The earlier version landed. The latest change was not applied.");
}

/// <summary>A file handed over with a request, its text as given (an empty file included) and its name marking where it came
/// from. A later version under the same name replaces it as the next revision; the brief stays the words alone.</summary>
public sealed record Material(string Name, string Text)
{
    public int Revision { get; init; } = 1;
    /// <summary>Who handed it over: the person, or the agent that opened or changed the request.</summary>
    [JsonInclude] public string? From { get; internal init; }

    internal string Label => $"{Name}, version {Revision}";

    // Each file under its name, version and who handed it over; its text exactly as given.
    public static string Render(IEnumerable<Material> materials) => string.Concat(materials.Select(m =>
        $"\n\n[Material {m.Label}{(m.From is { } from ? $", from {from}" : "")}]\n{m.Text}\n[End of material {m.Name}]"));

    /// <summary>The files after a change: each given replaces the one of its name, a new revision only if its text differs; the rest stay.</summary>
    internal static ImmutableList<Material> Replaced(ImmutableList<Material> kept, IEnumerable<Material> given, string from)
    {
        foreach (var file in given)
        {
            var at = kept.FindIndex(k => k.Name == file.Name);
            var next = file with { From = file.From ?? from, Revision = 1 };
            kept = at < 0 ? kept.Add(next) : kept[at].Text == file.Text ? kept : kept.SetItem(at, next with { Revision = kept[at].Revision + 1 });
        }
        return kept;
    }
}

public sealed record TaskPin(long Seq, string Commit, string Tree, string Head, bool Merged, string? Command, string? Hold);
public sealed record FixAttempt(TaskPin Before, IReadOnlyList<Check> Checks, string? Session = null, TaskPin? Submitted = null);

/// <summary>The writer's hand_back text and the changes in effect when it was written. Plain results carry the
/// reader's verdict. A repository assignment carries its summary alongside the line's delivery evidence.</summary>
public sealed record Draft(string Text, string Writer, int Changes)
{
    // Included so the record's history reads a draft back as Work wrote it.
    [JsonInclude] public string? Reader { get; internal init; }
    [JsonInclude] public string? Verdict { get; internal init; }
    [JsonInclude] public string? Findings { get; internal init; }
    [JsonInclude] public Runtime.Protocol.ReaderCompletion? Ran { get; internal init; }
    /// <summary>The writer's session was opened with its role's reviseOnce: a read fix of this draft can go back to the role once.</summary>
    internal bool Revise { get; init; }
    // The lead can change its request while the room is being returned.
    internal int? AnsweredFor { get; init; }
    /// <summary>The files in their versions when it was written, which a part's reply names as received.</summary>
    internal ImmutableList<Material> Materials { get; init; } = [];
}

public sealed record BoardItem(string Repository, string Folder, string Branch, string Title, string Brief, string Role,
    string? Workspace = null, string? Parent = null, string? After = null, RecordQuery? Retrospective = null)
{
    public bool Paused { get; internal init; }
    /// <summary>Only the words the person supplied at opening, apart from inherited or generated context.</summary>
    internal string? PersonBrief { get; init; }
    /// <summary>The files handed over with this request, each in its current version.</summary>
    [JsonInclude] public ImmutableList<Material> Materials { get; internal init; } = [];
    internal bool RestartWriter { get; init; }
    internal int Replacements { get; init; }
    internal bool LandedLate { get; init; }
    internal int Inputs => Notes.Count(n => n.Action == "redirect" || n.Author == Runtime.Protocol.RuntimeProtocol.Person && n.Action is null);
    public string? LastSession { get; internal init; }
    internal string? RetryReason { get; init; }
    internal bool Settling { get; init; }
    public string DisplayState => Paused ? "paused" : Status;
    /// <summary>Work with no repository: no registration, copy history or checks, only a room, a writer and a reader.</summary>
    [JsonIgnore] public bool Plain => Repository.Length == 0;
    /// <summary>Work its parent handed to a role at a place: it starts at once with only its own words, works where it was sent
    /// (a room, or a checkout of a registered repository under that repository's checks and landing) and owes its result to the
    /// parent. A child that is not a part shares its parent's line.</summary>
    [JsonInclude] public bool Part { get; internal init; }
    /// <summary>A part handed to a repository its lead's setting let it make: until <see cref="WorkService.Enrolled"/> gives its folder and main line,
    /// its staffing first has Copies make it and Configuration register it.</summary>
    [JsonInclude] public bool Create { get; internal init; }
    internal bool Unmade => Create && Folder.Length == 0;
    internal Note? Direction => Notes.FirstOrDefault(n => n.Action == "redirect");
    internal string Request => Direction?.Text ?? Brief;
    /// <summary>The last assignment this writer handed out, until the corresponding input was read.</summary>
    internal long Handed { get; init; }
    internal bool Yielding => Handed > Claim;
    internal bool Answers(BoardItem lead) =>
        Part && Parent == lead.Id && Status == "done" && !LandedLate && Draft?.AnsweredFor == lead.Inputs;
    public Draft? Draft { get; internal init; }
    /// <summary>The draft a read fix sent back to its role, carried whole into the reviser's start; the changes it was read
    /// under have had their one revision, whoever writes next and however often Daoris restarts.</summary>
    internal Draft? Revising { get; init; }
    internal int Revised { get; init; } = -1;
    // A person can refer to the wording of the last result even after the next writer has started.
    internal string? LastApproved { get; init; }
    internal bool Editable => !Paused && Status is "ready" or "working";
    internal bool Claimable => !Paused && !Settling && Status is "ready" or "readyToLand" or "person";
    // Reopen the person's request. Once a part has answered, its lead is no longer waiting for another reply.
    internal bool Accepts(string action) => ReturnTo is null && (Settled ? action == "redirect" && Plain && !Part && Status == "done" : action switch
    {
        "pause" => !Paused && Status != "abandoned",
        "resume" => Paused && !Settling && Holder is null && Status is not ("staffing" or "checking"),
        "stop" => true,
        "redirect" => true,
        _ => false,
    });
    public string Id { get; internal init; } = "";
    public string Status { get; internal init; } = "ready";
    public string? Holder { get; internal init; }
    public IReadOnlyList<string> Affected { get; init; } = [Repository];
    public DependencyCoverage Coverage { get; init; }
    public ImmutableList<string> Children { get; internal init; } = [];
    [JsonInclude] public ImmutableList<string> WaitingFor { get; internal init; } = [];
    public ImmutableList<Note> Notes { get; internal init; } = [];
    public string? Delivery { get; internal init; }
    public string? Commit => Pin?.Commit;
    [JsonIgnore] public TaskPin? Pin { get; internal init; }
    [JsonIgnore] public TaskPin? Previous { get; internal init; }
    [JsonIgnore] public FixAttempt? Fix { get; internal init; }
    internal string? Expected { get; init; }
    internal bool CanLand => Claimable && Status == "readyToLand" && Pin is not null && LastSession is not null;
    internal bool CanAbandon => Holder is null && !Paused && Status is "ready" or "waiting" or "readyToLand" or "person";
    public ImmutableList<Requirement> Requirements { get; internal init; } = [];
    public ImmutableList<LandingProof> Landings { get; internal init; } = [];
    internal bool Settled => Holder is null && Status is "done" or "abandoned";
    internal bool Stopping { get; init; }
    /// <summary>A project's request changed while Delivery checked the old one: that check can no longer finish it.</summary>
    internal bool Redirecting { get; init; }
    internal long Claim { get; init; }
    internal string? ReturnTo { get; init; }
    [JsonIgnore] public long Version { get; internal init; }
}

/// <summary>Work and the window fold the same small changes. The bus orders simultaneous edits.</summary>
public sealed partial class Board
{
    public static IReadOnlySet<string> Watched { get; } = new HashSet<string>(Transitions)
        { ReadRetry, Learned, DeliveryService.ReadBack, DeliveryService.Pinned, DeliveryService.Checked, DeliveryService.Landing, DeliveryService.Finished };
    readonly Dictionary<string, BoardItem> items = [];
    readonly List<Lesson> lessons = [];
    readonly HashSet<string> superseded = [];

    /// <summary>Every lesson recorded, in the order recorded: additions, replacements and withdrawals alike.</summary>
    public IReadOnlyList<Lesson> Lessons => lessons;

    /// <summary>Not replaced by a later lesson and not itself a withdrawal.</summary>
    internal bool InEffect(Lesson lesson) => !lesson.Withdrawn && !superseded.Contains(lesson.Id);

    /// <summary>Every assignment gets shared project lessons. Only the role's own writers get its private practice.
    /// A quotation cites the person's words without presenting the agent's account of why as the person's.</summary>
    public IEnumerable<Lesson> LessonsFor(BoardItem task, bool reader = false) =>
        lessons.Where(l => l.Workspace == task.Workspace && l.Repository == task.Repository && InEffect(l)
                && (l.Role is null || !reader && task.Retrospective is null && l.Role == task.Role))
            .Select(l => l.PersonSaid && l.Author != Runtime.Protocol.RuntimeProtocol.Person
                ? l with { Why = $"The person's own words in task {l.Task}, quoted exactly by {l.Author} and checked by Work." }
                : l);

    /// <summary>The snapshot a start pins, or null when there is nothing to hand.</summary>
    internal string? Pinned(BoardItem task, bool reader = false) =>
        LessonsFor(task, reader).ToArray() is { Length: > 0 } given ? JsonSerializer.Serialize(given, JsonSerializerOptions.Web) : null;

    /// <summary>The person's own words in this request: the brief when the person opened it, and what the person said on it.</summary>
    internal static bool PersonSaid(BoardItem task, string text) =>
        task.PersonBrief?.Contains(text, StringComparison.Ordinal) == true
        || task.Notes.Any(n => n.Author == Runtime.Protocol.RuntimeProtocol.Person && n.Text.Contains(text, StringComparison.Ordinal));
    public IEnumerable<BoardItem> Roots => items.Values.Where(t => t.Parent is null).OrderByDescending(t => t.Version);
    public BoardItem this[string id] => items[id];
    internal IEnumerable<BoardItem> All => items.Values;
    internal BoardItem? Find(string id) => items.GetValueOrDefault(id);

    // Replay the writer's input from the same offer, operation key and turn in Work and Views.
    // Only a receipt for that input can retire it. Retries change the key of the same offer.
    public static IReadOnlyList<string> OfferFacts { get; } = [Offered, Retrying];
    sealed record Input(string Task, long? Batch, bool Required, int? Entry = null);
    readonly Dictionary<string, Dictionary<string, Input>> pending = [];

    public void ObserveOffer(Stored row)
    {
        var change = row.Message;
        if (this[change.Subject] is not { Holder: { } session } task) return;
        if (change.Kind == Offered && change.Body == session && change.Text is not null)
        {
            if (!pending.TryGetValue(session, out var inputs)) pending[session] = inputs = [];
            inputs[CallKey(row.Seq)] = new(task.Id, change.Re, task.Plain || task.Part || change.Re is not null);
        }
        else if (change.Kind == Retrying && pending.TryGetValue(session, out var prior)
            && prior.Remove(CallKey(change.Re!.Value), out var input))
            prior[CallKey(row.Seq)] = input;
    }

    public bool WaitingOnTeam(BoardItem task) => !task.WaitingFor.IsEmpty ||
        task.Holder is { } holder && pending.ContainsKey(holder);

    internal bool Unread(string holder) => pending.TryGetValue(holder, out var inputs) && inputs.Values.Any(i => i.Required);

    BoardItem? Receive(SessionFact fact, Dictionary<string, Input> inputs)
    {
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Message, OperationId: { } key } message }
            && message.From == Runtime.Protocol.RuntimeProtocol.ServicePrefix + Member.Name && inputs.TryGetValue(key, out var offer))
            inputs[key] = offer with { Entry = message.N };
        int? received = fact switch
        {
            SessionFact.TurnStarted turn => turn.Input,
            SessionFact.Taken live => live.Entry,
            _ => null,
        };
        if (received is null) return null;
        foreach (var (sent, input) in inputs)
        {
            if (input.Entry != received) continue;
            inputs.Remove(sent);
            var task = this[input.Task];
            if (input.Batch == task.Handed) items[task.Id] = task = task with { Handed = 0 };
            if (inputs.Count == 0) pending.Remove(fact.Session);
            return task;
        }
        return null;
    }

    // A helper can outlive its parent. Keep its root until its own close, including
    // helpers started before the writer's claim made it onto the board.
    readonly Dictionary<string, string> helpers = [];
    internal string RootOf(string session) => helpers.GetValueOrDefault(session, session);
    internal IEnumerable<string> Helpers(string root) => helpers.Where(h => h.Value == root).Select(h => h.Key);

    // The task a session holds as its writer; never a helper's, a reader's or a part's lead.
    internal BoardItem? Holding(string session) => All.FirstOrDefault(t => t.Holder == session);

    /// <summary>Folds what Work and the window both read from a session: a helper's root, the release of a lead's folder, and
    /// what the person said to a writer in its own session, which goes on the task it holds as the person's words (Work's own
    /// words to the session, a redirect's among them, are already on the task as what they are).</summary>
    public BoardItem? Observe(SessionFact fact, long version)
    {
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Message, From: Runtime.Protocol.RuntimeProtocol.Person } said })
            return Holding(fact.Session) is { } held
                ? Update(held with { Notes = held.Notes.Insert(0, new(said.From, said.Text, Seat: said.Seat) { Session = fact.Session }) }, version) : null;
        if (pending.TryGetValue(fact.Session, out var inputs) && Receive(fact, inputs) is { } delivered) return delivered;
        if (fact is SessionFact.Requested { Parent: { } parent })
            helpers.Add(fact.Session, RootOf(parent.Session));
        if (fact is not SessionFact.Closed || !helpers.Remove(fact.Session, out var root) || helpers.ContainsValue(root))
            return null;
        var released = All.FirstOrDefault(t => t.Settling && t.LastSession == root);
        return released is null ? null : Update(released with { Settling = false }, version);
    }

    internal IEnumerable<BoardItem> Lineage(BoardItem task)
    {
        for (BoardItem? current = task; current is not null; current = current.Parent is { } id ? Find(id) : null)
            yield return current;
    }

    /// <summary>A task and the children on its line, each parent before its children in split order. A part works at its own
    /// place and heads a line of its own there.</summary>
    internal IEnumerable<BoardItem> Line(BoardItem head) => Walk(head, (_, child) => !child.Part);

    internal IEnumerable<BoardItem> Walk(BoardItem head, Func<BoardItem, BoardItem, bool> follow)
    {
        var next = new Stack<BoardItem>();
        next.Push(head);
        while (next.TryPop(out var task))
        {
            yield return task;
            foreach (var child in task.Children.Reverse().Select(c => items[c]).Where(c => follow(task, c))) next.Push(child);
        }
    }

    /// <summary>The heads of the lines that work in a repository, most recently changed first: its roots and the parts handed to it.</summary>
    internal IEnumerable<BoardItem> Heads(string repository) =>
        items.Values.Where(t => t.Repository == repository && (t.Parent is null || t.Part)).OrderByDescending(t => t.Version);

    internal BoardItem Head(BoardItem task) => Lineage(task).First(t => t.Parent is null || t.Part);

    internal BoardItem After(Message change) => After(change, 0);

    BoardItem After(Message change, long version)
    {
        T Read<T>() => JsonSerializer.Deserialize<T>(change.Body, JsonSerializerOptions.Web)!;
        var id = change.Subject;
        if (change.Kind == Opened)
        {
            var opened = Read<BoardItem>() with { Id = id };
            if (opened.Retrospective is null && (change.Attrs["author"] as Value.Text)?.V == Runtime.Protocol.RuntimeProtocol.Person)
                opened = opened with { PersonBrief = opened.Parent is null || opened.Part
                    ? opened.Brief : (change.Attrs["partBrief"] as Value.Text)?.V };
            var waits = opened.After is { } prior ? opened.WaitingFor.Insert(0, prior) : opened.WaitingFor;
            return waits.IsEmpty ? opened : opened with { Status = "waiting", WaitingFor = waits };
        }
        var task = items[id];
        // A lesson is the place's, not a change of the task it came from.
        if (change.Kind == Learned) return task;
        if (change.Kind == ReadRetry)
            return change.Body == LostReader && task.Plain && change.Re == task.Claim && task.Status == "checking" && !task.Stopping
                ? task with { Notes = task.Notes.Insert(0, new("service:work", "A replacement reader was requested after the restart.")) }
                : task;
        if (change.Kind == DeliveryService.ReadBack) return Judged(task, change);
        if (change.Kind is DeliveryService.Pinned or DeliveryService.Checked or DeliveryService.Landing or DeliveryService.Finished)
        {
            if (change.Re != task.Claim || task.Status != "checking" || task.Delivery is not null) return task;
            if (change.Kind == DeliveryService.Landing)
            {
                var history = task.Landings;
                var proof = Read<LandingProof>();
                return task with { Landings = Landing(history) ? history.SetItem(0, proof) : history.Insert(0, proof) };
            }
            if (change.Kind == DeliveryService.Pinned)
            {
                var candidate = Read<Candidate>();
                var pin = new TaskPin(version, candidate.Commit, candidate.Tree, candidate.Head,
                    candidate.Merged, candidate.Land, candidate.Hold);
                return task with { Pin = pin, Previous = task.Pin ?? task.Previous,
                    Fix = task.Fix is { Submitted: null } fix ? fix with { Submitted = pin } : task.Fix,
                    Requirements = [.. candidate.Checks.Select(check =>
                    new Requirement(candidate.Commit, candidate.Tree, check, "pending"))] };
            }
            if (change.Kind == DeliveryService.Checked)
            {
                var result = Read<Requirement>();
                var commit = result.CarriedTo?.Commit ?? result.Commit;
                var tree = result.CarriedTo?.Tree ?? result.Tree;
                if (task.Pin?.Commit != commit || task.Pin.Tree != tree) return task;
                var index = task.Requirements.FindIndex(r => r.Check == result.Check);
                return index < 0 ? task : task with { Requirements = task.Requirements.SetItem(index, result) };
            }
            if (task.Stopping && change.Body != "landed") return Stopped(task);
            // A changed request is written again; only a landing, which cannot be taken back, still stands, with the change unmet.
            if (task.Redirecting && change.Body != "landed") return Stopped(task) with { Delivery = "redirected", Redirecting = false };
            if (task.Redirecting) task = task with { Redirecting = false, LandedLate = true, Notes = task.Notes.Insert(0, Note.TooLate) };
            if (change.Body == "stale") task = Unpinned(task);
            // Delivery names the requirements behind its findings. A landing
            // failure can request a fix even when every requirement passed.
            if (change.Body == "fix" && task.Pin is { } origin)
            {
                var targets = change.Attrs["checks"] is Value.Text text
                    ? JsonSerializer.Deserialize<Check[]>(text.V, JsonSerializerOptions.Web)! : [];
                task = task with { Fix = new(origin, targets) };
            }
            return task with { Delivery = change.Body,
                Notes = change.Text is null ? task.Notes : task.Notes.Insert(0, new("service:delivery", change.Text)) };
        }
        if (change.Kind == Noted)
        {
            var note = Read<Note>();
            var materials = note.Materials is { } given ? Material.Replaced(task.Materials, given, note.Author) : task.Materials;
            // A change's versions are settled as it is made: its note keeps them for a session it reaches later, the record and its brief.
            if (note.Materials is { } brought) note = note with { Materials = [.. brought.Select(b => materials.Find(m => m.Name == b.Name)!)] };
            return task with
            {
                Notes = task.Notes.Insert(0, note),
                Paused = note.Action == "pause" || task.Paused && note.Action is not ("resume" or "stop"),
                // No one claims a part: one paused while its submission was checked goes on, written again, once resumed.
                RestartWriter = note.Action == "pause" ? task.Holder is not null || task.Status == "staffing" || task.Yielding
                        || task.Part && task.Status == "checking"
                    : task.RestartWriter || note.Action == "redirect" && (task.Plain || task.Part) && task.Paused && task.LastSession is not null,
                Stopping = note.Stops || task.Stopping && note.Action != "resume",
                RetryReason = note.Action == "staffing" ? note.Text : task.RetryReason,
                Redirecting = !note.Stops && (task.Redirecting || note.Action == "redirect" && !task.Plain && task.Status == "checking" && !task.Stopping),
                Revising = note.Action == "redirect" ? null : task.Revising,
                Materials = materials,
            };
        }
        return change.Kind switch
        {
            // Staffing ends any earlier holder's tenure: a writer lost to a restart is not a holder a stop could reach.
            Staffing => Unpinned(task) with { Status = "staffing", Holder = null, Draft = null, Stopping = false, Redirecting = false, Claim = change.Re!.Value, RetryReason = null,
                // A replacement names the lost session. Resuming after a pause has no such predecessor.
                Replacements = task.Replacements + (change.Text == "resume" && change.Body.Length > 0 ? 1 : 0),
                LastApproved = task.Draft?.Verdict == "pass" ? task.Draft.Text : task.LastApproved,
                Delivery = task.Delivery == "fix" ? "fix" : null },
            Claimed => task with { Holder = change.Body, LastSession = change.Body, Status = "working", RetryReason = null,
                Fix = task.Fix is { Submitted: null } attempt ? attempt with { Session = change.Body } : task.Fix },
            Waiting => task with { Status = "waiting", WaitingFor = Read<ImmutableList<string>>() },
            Woken => task with { Status = task.Holder is null ? "ready" : "working", WaitingFor = [] },
            Changed => task with { Status = change.Body, WaitingFor = [] },
            // What a writer handed back: plain work's result, or a part's summary of the change it submitted, which a landing
            // press resubmits unchanged.
            Checking => Unpinned(task) with { Holder = null, Status = "checking", Delivery = null,
                Draft = change.Text is { } text ? new Draft(text, change.Body, Changes(task.Part ? items[task.Parent!] : task))
                    {
                        AnsweredFor = task.Part ? items[task.Parent!].Inputs : null,
                        Revise = change.Attrs["reviseOnce"] is Value.Text { V: "true" }, Materials = task.Materials,
                    } : task.Draft, Revising = null,
                Affected = ((Value.Texts)change.Attrs["affected"]!).V,
                Coverage = JsonSerializer.Deserialize<DependencyCoverage>(((Value.Text)change.Attrs["coverage"]!).V, JsonSerializerOptions.Web),
                Claim = change.Re ?? task.Claim, Expected = task.CanLand ? task.Commit : null, Stopping = false },
            // An accepted submission still owns the copy until Finished. Only an unsent
            // submission can be dropped here. A racing acceptance is settled by its reply.
            DeliveryService.Cancelled => change.Text == "unsent" ? Stopped(task) with { Status = "ready" } : task,
            // A paused lead or part keeps its room and its outstanding replies until resume or stop.
            Released when task.Stopping && (task.Status == "checking" || task.Plain && !(task.Paused && (task.Yielding || task.Part))) => Stopped(task) with { Holder = null, Status = "ready" },
            Released => task with { Holder = null, Status = task.WaitingFor.IsEmpty ? "ready" : "waiting",
                // Its action keeps the reason out of the brief splits and analysis read; the next holder's start
                // carries it within the notes bound, else only counts it.
                Notes = change.Text is null ? task.Notes : task.Notes.Insert(0, new("service:work", change.Text, "ready")) },
            Returning => task with { Holder = null, Status = "returning", ReturnTo = change.Body, WaitingFor = [],
                Delivery = task.Delivery == "readyToLand" ? null : task.Delivery },
            Returned => task with { Status = task.ReturnTo!, ReturnTo = null, Paused = task.Paused && task.ReturnTo == "ready" },
            Enrolled => task with { Folder = change.Body, Branch = change.Text! },
            _ => throw new ArgumentException(change.Kind),
        };
    }

    // Only the reading of the current claim decides plain work. A pass returns the result to the person; anything
    // else waits on them with the reader's findings, never a silent retry.
    static BoardItem Judged(BoardItem task, Message change)
    {
        if (!task.Plain || change.Re != task.Claim || task.Status != "checking" || task.Delivery is not null || task.Draft is null)
            return task;
        if (task.Stopping) return Stopped(task);
        var report = JsonSerializer.Deserialize<ReadReport>(change.Body, JsonSerializerOptions.Web)!;
        // The same evidence a project's reading needs, less the proof copy: no earlier reader, only the writer to avoid.
        var writer = task.Draft.Writer;
        var (verdict, _, miss) = DeliveryService.Judge(report, s => !string.IsNullOrWhiteSpace(s) && s != writer, null);
        // A reader that never started has no session to show.
        var draft = task.Draft with { Reader = report.Session.Length == 0 ? null : report.Session, Ran = report.Reader, Verdict = miss is null ? verdict.Verdict : null,
            Findings = miss ?? verdict.Findings };
        var passed = miss is null && verdict.Verdict == "pass";
        // A read fix with whole evidence goes back to a role allowed to revise, once for the changes it was read under.
        // Any other outcome, or a second fix, waits for the person.
        var revise = miss is null && verdict.Verdict == "fix" && draft.Revise && !task.Paused && task.Revised != draft.Changes;
        if (revise) task = task with { Revising = draft, Revised = draft.Changes };
        return task with { Draft = draft, Delivery = passed ? "done" : revise ? "revise" : "person",
            // Its action carries the findings into the next writer's start, so no one has to copy them into a change.
            Notes = passed ? task.Notes : task.Notes.Insert(0, new("service:work", miss is null
                ? $"The reader asked for changes: {verdict.Findings}" : $"The draft was not read: {miss}", "ready")) };
    }

    /// <summary>The changes to a request in effect when a draft or a part's answer was written.</summary>
    internal static int Changes(BoardItem task) => task.Notes.Count(n => n.Action == "redirect");

    /// <summary>The newest landing is still under way: a later proof of it replaces it, and a stop ends it.</summary>
    static bool Landing(ImmutableList<LandingProof> history) => history is [{ State: "waiting" or "running" }, ..];

    /// <summary>The checked candidate no longer stands: it is kept as the previous one, and its requirements go with it.</summary>
    static BoardItem Unpinned(BoardItem task) => task with { Previous = task.Pin ?? task.Previous, Pin = null, Requirements = [] };

    static BoardItem Stopped(BoardItem task) => task with
    {
        Delivery = "stopped",
        Landings = Landing(task.Landings) ? task.Landings.SetItem(0, task.Landings[0] with { State = "stopped" }) : task.Landings,
        Requirements = [.. task.Requirements.Select(r => r.State is "running" or "pending"
            ? r with { State = "notRun", Reason = "Stopped.", Interrupted = true } : r)],
    };

    public BoardItem Fold(Message change, long version)
    {
        if (change.Kind == Learned)
        {
            var lesson = JsonSerializer.Deserialize<Lesson>(change.Body, JsonSerializerOptions.Web)!;
            lessons.Add(lesson);
            if (lesson.Replaces is { } old) superseded.Add(old);
            return items[change.Subject];
        }
        var next = After(change, version);
        // A single Resume or redirect can fund several starts. Delivery keys its jobs
        // by claim alone, so each writer needs its own staffing fact's sequence.
        if (change is { Kind: Staffing, Text: "open" or "resume" or "redirect" or "woken" or "revise" }) next = next with { Claim = version };
        var prior = Find(change.Subject);
        if (ReferenceEquals(next, prior)) return next;
        if (prior is null || prior.WaitingFor != next.WaitingFor || prior.Settled != next.Settled)
        {
            dependents = null;
            targets.Clear();
        }
        if (prior?.Holder is { } holder && next.Holder is null)
        {
            pending.Remove(holder);
            next = next with { Settling = helpers.ContainsValue(holder) };
        }
        return Update(next, version, change.Kind == Opened);
    }

    BoardItem Update(BoardItem next, long version, bool opened = false)
    {
        var task = items[next.Id] = next with { Version = version };
        // A record question can select just the child.
        if (task.Parent is not { } id || !items.ContainsKey(id)) return task;
        if (opened)
            items[id] = items[id] with { Children = items[id].Children.Add(task.Id), Handed = task.Part ? version : items[id].Handed };
        // Every ancestor is a selectable subtree. A change below it invalidates
        // an earlier steering preview, even if the list of children is unchanged.
        foreach (var ancestor in Lineage(items[id]))
            items[ancestor.Id] = ancestor with { Version = version };
        return task;
    }
}
