using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;
using F = Daoris.Runtime.SessionFact;

namespace Daoris.Views;

/// <summary>What happened to a request, one line for each thing its person would tell: who asked, who took it up, what was asked and answered,
/// whom it went to and why, what came back, how it was read and what was allowed. Turns, runs and entries stay in the conversation a line
/// leads to. A line about something still going on is told again in its place, never twice.</summary>
sealed class Story(string id, IReadOnlyDictionary<string, SessionHeader> sessions)
{
    sealed class Line(string id, Evidence evidence, DateTimeOffset at)
    {
        Row? row;
        readonly DateTimeOffset since = at;
        public string Id => id;
        /// <summary>An agent, named as it ran then, or the person or Daoris.</summary>
        public ModelVoice? Voice { get; init; }
        public Words? Author { get; init; }
        public Handover? Handover { get; init; }
        public string? Target { get; init; }
        public IReadOnlyList<BoardMaterial>? Materials { get; init; }
        public int? Draft { get; init; }
        public ReturnedResult? Returned { get; init; }
        public required Words Words { get; set; }
        public string? Text { get; set; }
        public Signal Signal { get; set; }
        public long Version { get; set; }
        public DateTimeOffset At { get; set; } = at;

        public Row Row
        {
            get
            {
                var version = Math.Max(Version, Math.Max(Voice?.Version ?? 0, Handover?.Version ?? 0));
                if (row?.Version == version) return row;
                var who = Voice is null ? Author! : new("views.who", new Dictionary<string, string> { ["name"] = Voice.Name });
                return row = new(id, "step", version, Words, since, At, evidence)
                    { Text = Text, Detail = Handover?.Detail, Signal = Signal, Returned = Returned, Step = new(who, Target, Materials) { Draft = Draft } };
            }
        }
    }

    // A permission's receipt is a line too. Its own row keeps every later word about it.
    readonly List<(Line? Line, long Receipt)> lines = [];
    readonly HashSet<long> receipts = [];
    readonly Dictionary<string, Line> asking = [], reading = [], limited = [];
    readonly Dictionary<string, string> notes = [];
    readonly Dictionary<string, HandedAt> handed = [];
    // The person's words by their entry there, so that a change of them is told in the same line.
    readonly Dictionary<(string Session, int Entry), Line> said = [];
    readonly Dictionary<(string Session, ActId Act), Line> unproven = [];
    Line? checks, moving;
    bool started, dropped;
    long pos;
    Evidence evidence = new(0);
    DateTimeOffset at;

    public int Count => lines.Count;

    public IEnumerable<Row> Tail(int count, Func<long, Row> receipt) =>
        lines.Skip(Math.Max(0, lines.Count - count)).Select(l => l.Line?.Row ?? receipt(l.Receipt));

    /// <summary>What was said and done, for a search. A permission's receipt says nothing a person would look for.</summary>
    public IEnumerable<Row> Told => lines.Select(l => l.Line?.Row).OfType<Row>();

    /// <summary>How many of the latest lines reach back to one of them.</summary>
    public int Reach(string? line) => line is null || lines.FindIndex(l => l.Line?.Id == line) is not (>= 0 and var at) ? 0 : lines.Count - at;

    static readonly Words Daoris = new("views.shell");
    static Words Say(string key) => new($"views.story.{key}");
    static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);
    static IReadOnlyList<BoardMaterial>? Files(IReadOnlyCollection<Material>? files) =>
        files is not { Count: > 0 } ? null : [.. files.Select(BoardMaterial.Of)];

    // An agent speaks in its own name. The services behind a request are one Daoris to the person.
    (ModelVoice? Voice, Words? Author) By(string? author, string? seat = null)
    {
        if (author?.StartsWith(RuntimeProtocol.SessionPrefix, StringComparison.Ordinal) == true
            && sessions.TryGetValue(author[RuntimeProtocol.SessionPrefix.Length..], out var session)) return (session.Voice, null);
        return (null, author is null || author.StartsWith(RuntimeProtocol.ServicePrefix, StringComparison.Ordinal)
            ? Daoris : Words.Author(Entry.Message, author, seat));
    }
    (ModelVoice? Voice, Words? Author) Agent(string? session) => session is null ? (null, Daoris) : By(RuntimeProtocol.SessionPrefix + session);

    void Now(long pos, Evidence evidence, DateTimeOffset at) => (this.pos, this.evidence, this.at) = (pos, evidence, at);

    Line Tell(string key, (ModelVoice? Voice, Words? Author) who, Signal signal, string? text = null, string? target = null,
        IReadOnlyList<BoardMaterial>? files = null, Handover? handover = null, int? draft = null, ReturnedResult? returned = null)
    {
        var line = new Line($"{id}/step/{lines.Count + 1}", evidence, at)
        {
            Voice = who.Voice, Author = who.Author, Target = target, Materials = files, Handover = handover, Draft = draft, Returned = returned,
            Words = Say(key), Text = string.IsNullOrWhiteSpace(text) ? null : text, Signal = signal, Version = pos,
        };
        lines.Add((line, 0));
        return line;
    }

    void Retell(Line line, Words words, Signal signal, string? text = null) =>
        (line.Words, line.Signal, line.Text, line.Version, line.At) =
            (words, signal, string.IsNullOrWhiteSpace(text) ? null : text, pos, at);

    void Close(Dictionary<string, Line> open, string session)
    {
        if (open.Remove(session, out var line)) (line.Signal, line.Version) = (Signal.Rest, pos);
    }

    /// <summary>One change of this task, as Records reads it.</summary>
    public void Tell(TaskHistory change, BoardItem? before, BoardItem task, long pos, long? re)
    {
        Now(pos, new(change.Seq, re), change.At);
        if (before is null)
        {
            Tell(task.Retrospective is null ? "asked" : "retrospective", By(change.Author, change.Seat), Signal.Person, task.Brief, files: Files(task.Materials));
            return;
        }
        if (before.Holder != task.Holder && task.Status != "checking") Unproven(task);
        if (before.Holder is null && task.Holder is { } writer)
        {
            Tell(started ? "continued" : "started", Agent(writer), Signal.Live, target: $"session/{writer}");
            started = true;
        }
        if (before.Status != "checking" && task.Status == "checking")
        {
            if (change.StepIn is not null) Tell("land", By(change.Author, change.Seat), Signal.Person);
            else Tell(task.Plain ? "result" : "submitted", Agent(change.Draft?.Writer ?? change.Session), Signal.Live,
                change.Draft is { Text.Length: 0, Files: { } named } ? string.Join("\n", named.Select(f => f.Name)) : change.Draft?.Text,
                (change.Draft?.Writer ?? change.Session) is { } from ? $"session/{from}" : null,
                draft: string.IsNullOrWhiteSpace(change.Draft?.Text) ? null : change.Draft.Number);
        }
        // Taking a version changes what it is, not what its reader found. The person's own line says so.
        else if (change.Draft is { Accepted: false } draft) Read(draft.Reader, draft.Verdict, draft.Findings, ModelVoice.Of(draft.Ran));
        // What each of them read is not what will be decided on. That ends a reading and is no failure of its reader (note 222).
        if (task.OvertookReading(before))
            foreach (var line in reading.Values.Where(l => l.Signal == Signal.Live)) Retell(line, Say(Overtaken), Signal.Rest);
        if (change.Checks is { } results && !task.Requirements.IsEmpty)
        {
            if (checks is null || before.Pin != task.Pin) checks = Tell("checks", (null, Daoris), Signal.Live);
            var passed = task.Requirements.Count(r => r.State == "passed");
            Retell(checks, new("views.story.checks", new Dictionary<string, string>
                { ["passed"] = Number(passed), ["total"] = Number(task.Requirements.Count) }),
                task.Requirements.Any(r => r.State is "failed" or "notRun") ? Signal.Fail : passed == task.Requirements.Count ? Signal.Ok : Signal.Live);
            foreach (var review in results.Select(r => r.Review).OfType<Delivery.Review>())
                Read(review.Session, review.Verdict, review.Findings, $"{review.Provider} · {review.Model}");
        }
        // Plain work's outcome is its reading, told above. A stop or a change is already the person's own line.
        if (change.Delivery is { } outcome && !task.Plain && outcome is not ("stopped" or "redirected" or "reread"))
            // Nothing checked a change whose project declares no checks, so it is not told as one that passed.
            Tell(outcome == "readyToLand" && task.Requirements.IsEmpty ? "unchecked" : outcome, (null, Daoris),
                outcome == "readyToLand" && task.Requirements.IsEmpty ? Signal.Rest : outcome is "landed" or "readyToLand" or "unchanged" or "done" ? Signal.Ok : Signal.Fail,
                change.Note?.Text);
        // A part's return is already its own line (Part). What another task brought is told here.
        else if (change.Note is { } note && change.Draft is null or { Accepted: true } && !(note.Task is { } part && task.Children.Contains(part))) Said(note, before.Holder);
        if (!dropped && task.Status != before.Status && (change.StepIn?.Verb == "abandon" || task.Status == "abandoned"))
        {
            dropped = true;
            Tell("dropped", change.StepIn is null ? (null, Daoris) : By(change.Author, change.Seat), Signal.Rest);
        }
    }

    const string Overtaken = "overtaken";

    // What a writer that is gone began and nobody saw end. Whoever goes on is told to look before doing it again, and so is the person. The task's
    // own folder shows for itself what became of a file there.
    void Unproven(BoardItem task)
    {
        foreach (var act in task.Unproven)
            if (!act.Inside && !unproven.ContainsKey((act.Session, act.Act)))
                unproven[(act.Session, act.Act)] = Tell("unproven", Agent(act.Session), Signal.Fail,
                    act is { Door: false, Does: "run", Asked: not null } ? act.Asked : $"{act.Does} {act.Asked}", $"session/{act.Session}");
    }

    /// <summary>The record says at last what became of an act told as unknown. It is told in the same line.</summary>
    public void Proven(BoardItem task, Observation read)
    {
        if (unproven.Count == 0) return;
        foreach (var act in task.Acts)
            if (act.Receipt is not (Receipt.Open or Receipt.Unknown) && unproven.Remove((act.Session, act.Act), out var line))
            {
                Now(read.Pos, new(read.Seq, read.Re), read.At);
                Retell(line, Say(act.Receipt == Receipt.Done ? "proven" : "unfinished"), act.Receipt == Receipt.Done ? Signal.Ok : Signal.Fail, line.Text);
            }
    }

    void Said(Note note, string? holder)
    {
        var who = By(note.Author, note.Seat);
        switch (note.Action)
        {
            // Work tries a refused start again by itself. The same refusal is one line, however often it was tried.
            case WorkProtocol.Unstaffed when lines is [.., { Line: { Words.Key: "views.story.unstarted" } last }] && last.Text == note.Text:
                Retell(last, last.Words, last.Signal, last.Text);
                break;
            case WorkProtocol.Unstaffed: Tell("unstarted", who, Signal.Fail, note.Text); break;
            case WorkProtocol.Freed: Tell("released", who, Signal.Fail, note.Text); break;
            case WorkProtocol.Replied or WorkProtocol.Unanswered:
                Tell(note.Action == WorkProtocol.Replied ? "returned" : "unanswered", Agent(note.Session), note.Action == WorkProtocol.Replied ? Signal.Ok : Signal.Fail, note.Text,
                    note.Task is { } from ? $"task/{from}" : null);
                break;
            case WorkProtocol.Yielded: Tell("yield", who, Signal.Rest, note.Text); break;
            // Work told whoever can move it that it stands still. With nobody named, that is the person.
            case WorkProtocol.Telling: Tell("told", who, note.Standing is { With: null } ? Signal.You : Signal.Rest, note.Text); break;
            // Whoever goes on with it is named by the line that tells they began.
            case WorkProtocol.Reassigned:
                Tell(note.Action, who, Signal.Move, target: holder is null ? null : $"session/{holder}").Words =
                    new("views.story.reassign", new Dictionary<string, string> { ["role"] = note.To!.Role });
                break;
            case { } action: Tell(action, who, Signal.Person, note.Text, files: Files(note.Materials)); break;
            default: Tell(note.Author == RuntimeProtocol.Person ? "said" : "noted", who, note.Author == RuntimeProtocol.Person ? Signal.Person : Signal.Rest, note.Text); break;
        }
    }

    // A reading is one line from its start to its verdict. A reader that never started has no line to finish.
    void Read(string? session, string? verdict, string? findings, string ran)
    {
        var (words, signal) = (Say(verdict ?? "unread"), verdict == "pass" ? Signal.Ok : Signal.Fail);
        if (session is not null && reading.Remove(session, out var line)) Retell(line, words, signal, findings);
        else
        {
            var who = Agent(session);
            if (who.Voice is null && ran.Length > 0) who = (null, new("views.who", new Dictionary<string, string> { ["name"] = ran }));
            Tell(verdict ?? "unread", who, signal, findings, session is null ? null : $"session/{session}");
        }
    }

    /// <summary>A part this task handed out, or a step of it: when it was given and when it came back.</summary>
    public void Part(TaskHistory change, BoardItem? before, BoardItem part, long pos, long? re)
    {
        Now(pos, new(change.Seq, re), change.At);
        var target = $"task/{part.Id}";
        if (before is null) handed[part.Id] = new(Tell(part.Part ? "gave" : "added", By(change.Author, change.Seat), Signal.Move, part.Title, target).Id);
        else if (part.Holder is null && part.Status != before.Status && part.Status is "done" or "abandoned")
            handed[part.Id] = Handed(part) with { Back = Tell(part.Status == "done" ? "returned" : "unanswered", Agent(part.LastSession),
                part.Status == "done" ? Signal.Ok : Signal.Fail, part.Title, target, returned: ReturnedResult.Of(part)).Id };
        else if (!part.Settled) handed[part.Id] = Handed(part) with { Back = null };
    }

    HandedAt Handed(BoardItem part) => handed.GetValueOrDefault(part.Id) ?? new(null);

    /// <summary>The lines here that tell of a part.</summary>
    public HandedAt? HandedAt(string part) => handed.GetValueOrDefault(part);

    public void Learned(Lesson lesson, Stored fact, long pos)
    {
        Now(pos, new(fact.Seq, fact.Message.Re), fact.At);
        Tell(lesson.Withdrawn ? "forgot" : "learned", By(lesson.Author, lesson.Seat), Signal.Rest, lesson.Text);
    }

    /// <summary>One fact of a conversation that works on this task.</summary>
    public void Tell(Observation read, SessionHeader session)
    {
        Now(read.Pos, new(read.Seq, read.Re), read.At);
        var (key, target, who) = (session.Id, $"session/{session.Id}", ((ModelVoice?)session.Voice, (Words?)null));
        switch (read.Fact)
        {
            case F.Requested { ReadOnly: true }: reading[key] = Tell("reading", who, Signal.Live, target: target); break;
            // Whom it asked and what came of it are told where the turn to them is.
            case F.Requested { Parent: { } parent } start when parent.Session != key:
                Tell(start.Colleague ? "consulted" : "helper", Agent(parent.Session), Signal.Move, start.Brief, Exchanges.Row(key));
                break;
            case F.ActEnded { Question: { } asked } when session.Current.Questions.TryGetValue(asked, out var question):
                Tell("consulted", who, Signal.Move, question.Text, Exchanges.Row(Number(asked)));
                break;
            case F.Entered { Entry: { Kind: Entry.Message, From: RuntimeProtocol.Person } words }:
                said[(key, words.N)] = Tell(asking.ContainsKey(key) ? "answered" : "said", (null, Words.Author(words.Kind, words.From, words.Seat)), Signal.Person, words.Text, target);
                Close(asking, key);
                break;
            case F.Revised change when said.TryGetValue((key, change.Entry), out var changed): Retell(changed, changed.Words, changed.Signal, change.Text); break;
            case F.Unsaid gone when said.Remove((key, gone.Entry), out var back): Retell(back, Say("unsaid"), Signal.Rest, back.Text); break;
            // The words an agent hands its work over with are the act's own input. What the next one reads is a composed copy.
            case F.ActIntended { Door: RuntimeProtocol.HandOverDoor } act:
                notes[key] = JsonElement.Parse(act.Input) is { ValueKind: JsonValueKind.Object } input
                    && input.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "";
                break;
            case F.Moved move:
                notes.Remove(key, out var note);
                if (move.Back is null || moving is null) moving = Moves(session.Handed!, note, target);
                else Undo(session.Handed!, target);
                break;
            case F.Waiting when !limited.ContainsKey(key): limited[key] = Tell("limit", who, Signal.Rest, target: target); break;
            case F.TurnStarted:
                Close(asking, key);
                limited.Remove(key);
                break;
            case F.Became { State: SessionState.WaitingOnPerson } when session.Asks || session.Covered:
                if (asking.TryGetValue(key, out var open)) Retell(open, open.Words, Signal.You, session.Row.Question ?? open.Text);
                else asking[key] = session.Interrupted ? Tell("interrupted", (null, new("views.entry.message")), Signal.You, target: target)
                    : Tell("asks", who, Signal.You, session.Row.Question, target);
                break;
            case F.Became { State: SessionState.Stopped }:
                Close(asking, key);
                // Stop need not close the session. A later report still belongs to this reading.
                if (reading.TryGetValue(key, out var stopped) && stopped.Signal == Signal.Live) Retell(stopped, Say("unread"), Signal.Rest);
                break;
            case F.Became: Close(asking, key); break;
            case F.Closed closed:
                Close(asking, key);
                // A reading cut off by a restart or a failure has no verdict. Another reader's own line follows it. One that was let go stays that.
                if (closed.Failed is { } why && reading.Remove(key, out var cut) && cut.Words.Key != Say(Overtaken).Key) Retell(cut, Say("unread"), Signal.Fail, why);
                break;
        }
    }

    // The person, an agent or a limit moves the work on. Only an agent leaves a note with it.
    Line Moves(Handover handover, string? note, string target) => Tell(handover.Kind, handover.Kind switch
    {
        "agent" => (handover.From, null),
        "handover" => (null, new("views.entry.message")),
        _ => (null, Daoris),
    }, Signal.Move, note, target, handover: handover);

    // A hand-over that could not be prepared and its return are one line, as they are one row in the conversation.
    void Undo(Handover back, string target)
    {
        var index = lines.FindIndex(l => l.Line == moving);
        var told = new Line(moving!.Id, evidence, at) { Author = Daoris, Target = target, Handover = back, Words = Say(back.Kind), Signal = Signal.Fail, Version = pos };
        lines[index] = (told, 0);
        moving = null;
    }

    /// <summary>A permission for one of its conversations was answered, or ended on its own.</summary>
    public bool Decided(long receipt)
    {
        if (!receipts.Add(receipt)) return false;
        lines.Add((null, receipt));
        return true;
    }
}
