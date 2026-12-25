using System.Globalization;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;

namespace Daoris.Views;

/// <summary>One vocabulary for the header and the window's request builder.</summary>
public static class SessionActs
{
    static readonly (string Name, Verb Verb, string Kind)[] all =
    [
        ("send", new Verb.Say("", RuntimeProtocol.Person), RuntimeProtocol.Say),
        ("interrupt", new Verb.Interrupt(), RuntimeProtocol.Interrupt),
        ("stop", new Verb.Stop(), RuntimeProtocol.Stop),
        ("resume", new Verb.Resume(), RuntimeProtocol.Resume),
        // A press can name whom to go on with, which more sessions take than the role's own order.
        ("move", new Verb.Move(new Cast()), RuntimeProtocol.Move),
        ("compact", new Verb.Compact(), RuntimeProtocol.Compact),
    ];

    // Each of these is about one waiting message, so the message offers them and the header does not.
    static readonly (string Name, Func<int, Verb> Verb, string Kind)[] queued =
    [
        ("advance", n => new Verb.Advance(n), RuntimeProtocol.Advance),
        ("revise", n => new Verb.Revise(n, ""), RuntimeProtocol.Revise),
        ("unsay", n => new Verb.Unsay(n), RuntimeProtocol.Unsay),
    ];

    public static string? Kind(string name) => all.FirstOrDefault(s => s.Name == name).Kind ?? queued.FirstOrDefault(s => s.Name == name).Kind;

    /// <summary>Whether the act is about one waiting message, which its press names.</summary>
    public static bool OnQueue(string name) => queued.Any(s => s.Name == name);

    internal static IReadOnlyList<string> Queued(Session session, int number) => [.. queued
        .Where(act => Machine.Refusal(session, act.Verb(number)) is null && (act.Name != "advance" || Behind(session, number))).Select(act => act.Name)];

    static bool Behind(Session session, int number) =>
        session.Waiting.FirstOrDefault(n => session.EntryAt(n).Kind == Entry.Message) is var first && first != 0 && first != number;

    internal static IEnumerable<string> Offered(Session session, bool covered)
    {
        var accepted = all.Where(act => Machine.Refusal(session, act.Verb) is null).Select(act => act.Name).ToArray();
        return !covered && accepted.Contains("send") ? accepted : accepted.Where(name => name is not ("send" or "interrupt"));
    }
}

/// <summary>The session list needs the latest fold even when its conversation is closed.
/// Keep the original request across attempts and the close across later outcomes.</summary>
sealed class SessionHeader(SessionFact.Requested start, DateTimeOffset since, long begun, IReadOnlyDictionary<string, RoomWait> waiting,
    WorkMessages messages)
{
    (Session Session, long Version, DateTimeOffset At, Evidence Evidence) latest;
    SessionFact.Closed? close;
    Report.Ran? lastTurn;
    string? lastSite;
    Cast? resolved;
    // The move whose recipient has not told of itself yet.
    Handover? relay;
    AttemptHashes? hashes;
    (Row Row, Row Own, Words? Wait, bool Asks)? painted;
    bool covered;
    bool waitingForTasks;
    // What was handed out from this conversation (Requests.Follow), who works on it, whether any of it is still out, and one of those that waits for the person.
    IReadOnlyList<string> handed = [];
    IReadOnlyList<string> theirs = [];
    bool awaiting;
    Standing? needs;
    string? title;
    // The folder the person chose. One Daoris made, for a conversation or a task's checkout, is nobody's project.
    string? chosen = start.Own ? null : start.Folder;
    readonly Voices voices = new(start.Role);
    // The agent's last words in this turn, and whether the person cut the turn short: what a stop to wait for the person is about.
    string? said;
    // What was said here that the person can read, oldest first: the last that stands, and whatever still waits, since that can be taken back.
    readonly List<(string? Text, long Pos, int Line)> spoken = [];
    (string? Text, long Pos, int Line) Last => spoken.FindLast(s => !string.IsNullOrWhiteSpace(s.Text));
    CompactionView? compaction;
    readonly List<string> helpers = [];
    readonly List<BranchEnd> branches = [];
    readonly List<SessionHeader> seats = [], started = [];

    public SessionFact.Requested Start => start;
    public string Id => start.Session;
    /// <summary>The task this conversation works on: the one its start named, the one it claimed, or the one of the writer it helps.</summary>
    public string? Task { get; private set; }
    public ModelVoice Voice => voices.Now;
    public Handover? Handed { get; private set; }
    public bool Interrupted { get; private set; }
    /// <summary>A live permission card stands over the conversation. Only that card can move it on.</summary>
    public bool Covered => covered;
    /// <summary>It calls for the person's attention itself, beyond a normal unread reply. A part it handed out asks in its own name.</summary>
    public bool Asks => !covered && Header.Asks;
    /// <summary>The person opened it themselves: it works on no task and helps nobody.</summary>
    public bool Direct => Task is null && start is { Task: null, Parent: null, Lease: null };
    public bool HasHandedOut => handed.Count > 0;

    public bool HandOut(string[] parts, string[] workers, bool awaited, Standing? asking)
    {
        if (handed.SequenceEqual(parts) && theirs.SequenceEqual(workers) && awaiting == awaited && (needs is null ? asking is null : needs.Same(asking))) return false;
        (handed, theirs, awaiting, needs) = (parts, workers, awaited, asking);
        Refresh();
        return true;
    }

    /// <summary>Something came of what it handed out while it can say nothing itself.</summary>
    public void News(long pos)
    {
        Navigation = Navigation.Observe(pos, news: true);
        Refresh();
    }
    public string? Failed => close?.Failed;
    public DateTimeOffset At => latest.At;
    /// <summary>What the person or its agent said last, by its line.</summary>
    public string? LastLine { get; private set; }
    /// <summary>The position it began at, so the conversations of a request read in the order they started.</summary>
    public long Since => begun;

    public void Join(string task, string title, string? folder)
    {
        (Task, this.title, chosen) = (task, title, folder);
        Refresh();
    }

    /// <summary>Someone the person asked into this chat (note 152). To the person both are one conversation, and this one's row is its entry.</summary>
    public void Seat(SessionHeader other)
    {
        seats.Add(other);
        helpers.Add($"session/{other.Id}");
        Refresh();
    }

    public IReadOnlyList<string> Members => [Id, .. seats.Select(s => s.Id)];

    /// <summary>Something moved with one of the others in the chat.</summary>
    public void Stir(long? news = null)
    {
        if (news is { } pos) Navigation = Navigation.Observe(pos, news: true);
        Refresh();
    }

    /// <summary>What this session itself can be asked, whatever its chat's row offers for all of them.</summary>
    public IReadOnlyList<string> Acts => Header.Own.Acts;

    public void Help(SessionHeader session)
    {
        // A helper can use the conversation folder without having chosen it as a project.
        if (start.Own && start.Folder == session.Start.Folder)
        {
            session.chosen = null;
            session.Refresh();
        }
        started.Add(session);
        helpers.Add($"session/{session.Id}");
        Refresh();
    }

    /// <summary>The colleagues and helpers whoever is in this conversation started, oldest first.</summary>
    public IReadOnlyList<SessionHeader> Helpers => started;

    static BranchEnd End(string place, BranchPoint from) =>
        new($"session/{place}", $"session/{from.Session}/entry/{from.Instead ?? from.Entry}", from.Instead is not null);

    /// <summary>The person opened another conversation from a line of this one.</summary>
    public void Branch(string session, BranchPoint from)
    {
        branches.Add(End(session, from));
        Refresh();
    }

    public bool WaitForTasks(bool value)
    {
        if (waitingForTasks == value) return false;
        waitingForTasks = value;
        if (Current.State != SessionState.WaitingOnPerson) return false;
        Refresh();
        return true;
    }
    bool quiet;

    public Session Current => latest.Session;
    /// <summary>The provider whose driver has this conversation at work, none while it waits or rests.</summary>
    public string? Driving => latest.Session is { State: SessionState.Starting or SessionState.Working or SessionState.Acting, ExitWait: false, LimitWait: null }
        ? resolved?.Provider : null;
    public EntryNavigation Navigation { get; private set; } = new();

    public void Edit(NavigationEdit edit, long pos)
    {
        Navigation = Navigation.Apply(edit, pos);
        latest.Version = Math.Max(pos, latest.Version + 1);
        painted = null;
    }

    // While only its text arrives, the time beside a session may lag by this much.
    static readonly TimeSpan Lag = TimeSpan.FromSeconds(30);
    DateTimeOffset told;

    /// <summary>True when its row has to be painted again. Text and readings leave the folded status as it was,
    /// so they move nothing but the time beside it.</summary>
    public bool Observe(Observation read)
    {
        var (fact, version, seq, re, at) = read;
        var changed = latest.Session is null || Session.MovesStatus(fact) || at - told >= Lag;
        var session = Session.FoldStatus(latest.Session, fact, seq, at);
        // The turn that writes a summary is the runtime's own. It answers nobody, and what the agent last said to the person still stands.
        var summary = session.Runs is [.., { Summary: not null }];
        if (fact is SessionFact.TurnEnded && !summary && compaction is { Open: false }) compaction = null;
        compaction = CompactionView.Next(compaction, fact, session);
        var own = fact is SessionFact.TurnEnded ? summary : compaction is not null && fact is SessionFact.Became { State: SessionState.WaitingOnPerson };
        Navigation = Navigation.Observe(read.Pos, !own && EntryNavigation.News(fact));
        Handed = voices.Observe(fact, session, version);
        if (Handed is { Move.InPlace: false }) relay = Handed;
        else if (fact is SessionFact.TurnRan or SessionFact.TurnEnded or SessionFact.Closed) relay = null;
        latest = (session, Math.Max(version, latest.Version + 1), EntryNavigation.Dates(fact, session.State) ? at : latest.At, new(seq, re));
        if (fact is SessionFact.Opened opened) (hashes, resolved) = (opened.Hashes, opened.Resolved);
        if (fact is SessionFact.Closed closed) close = closed;
        if (fact is SessionFact.TurnStarted && !summary) (lastTurn, said, Interrupted) = (null, null, false);
        if (fact is SessionFact.TurnEnded ended && !summary) (lastTurn, Interrupted) = (ended.Ran, ended.InterruptedBy == InterruptSource.Person);
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Said } words }) said = words.Text;
        if (fact is SessionFact.Entered { Entry: var entry } && !(summary && entry.Kind == Entry.Partial) && Readable(entry) is { } readable) Say(entry.N, readable, read.Pos);
        else if (fact is SessionFact.Revised change && spoken.FindIndex(s => s.Line == change.Entry) is >= 0 and var index) spoken[index] = spoken[index] with { Text = change.Text };
        else if (fact is SessionFact.Unsaid gone) spoken.RemoveAll(s => s.Line == gone.Entry);
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Brief or Entry.Message or Entry.Said } line }) LastLine = $"session/{Id}/entry/{line.N}";
        if (fact is SessionFact.RunOpened { Summary: null } run) (resolved, lastSite) = (run.Cast, run.Site ?? "");
        if (fact is SessionFact.Moved move) resolved = move.To;
        painted = null;
        if (changed) told = at;
        return changed;
    }

    // An entry is worded for the agent that reads it. What it is and who sent it say whether the person can read it too, never its wording. The transcript
    // keeps every line, and what an act took and gave is read there.
    string? Readable(Entry entry) => entry.Kind switch
    {
        Entry.Said or Entry.Partial => entry.Text,
        // The person's own stay as they are, since they come back to the box when they are taken back.
        Entry.Message when entry.From == RuntimeProtocol.Person => entry.Text,
        Entry.Message when entry.From!.StartsWith(RuntimeProtocol.ServicePrefix, StringComparison.Ordinal) =>
            messages.Return(entry) is { } part ? part.Result is null ? null : part.Text : messages.Passed(entry),
        Entry.Message or Entry.Question => Alone(entry),
        _ => null,
    };

    // An agent's words without the list of files put after them for whoever reads them.
    static string Alone(Entry entry) => NamedFile.Separate(entry.Text, entry.Files).Words;

    bool Waits(int line) => PendingInput.States(Current).Any(input => input.Number == line);

    /// <summary>Something was said here that the person can read.</summary>
    public void Say(int line, string text, long pos)
    {
        var waits = Waits(line);
        // A file sent alone has no words yet. The person can still give it some.
        if (!waits && string.IsNullOrWhiteSpace(text)) return;
        if (!waits) spoken.RemoveAll(s => !Waits(s.Line));
        spoken.Add((text, pos, line));
        painted = null;
    }

    // Words that wait, as the person reads them. A task and a part that came back without a result go by their title, and what is only for the agent has none.
    string Pending(Entry entry) => entry.Kind == Entry.Brief ? SessionRows.Talks(start) || start.Parent is not null ? Alone(entry) : title ?? ""
        : spoken.Find(s => s.Line == entry.N).Text ?? messages.Return(entry)?.Text ?? "";

    // A burst of fragments can change the session many times before the next paint.
    // Read its preview and guards once for the version the person actually sees.
    (Row Row, Row Own, Words? Wait, bool Asks) Header => painted ??= Compose() is var (own, wait, asks) ? (seats.Count == 0 ? own : Whole(own), own, wait, asks) : default;
    public Row Row => Header.Row;
    /// <summary>What this session's row says of itself alone, whoever else its chat has.</summary>
    public Row Own => Header.Own;

    // Whoever needs the person speaks for the chat, then whoever is at work. While all of them rest, one that could not go on does not hide the others' answers.
    Row Whole(Row own)
    {
        Row[] all = [own, .. seats.Select(s => s.Header.Own)];
        var lead = all.FirstOrDefault(r => r.Section == SessionSection.NeedsYou) ?? all.FirstOrDefault(r => r.Section == SessionSection.Active)
            ?? all.FirstOrDefault(r => r.Signal is not Views.Signal.Fail && r.Acts.Contains("send")) ?? own;
        SessionHeader[] chat = [this, .. seats];
        return own with
        {
            Seats = [ChatSeat.Of(own, Current), .. seats.Select(s => ChatSeat.Of(s.Header.Own, s.Current))],
            Section = lead.Section, Signal = lead.Signal, Detail = lead.Detail, Until = lead.Until, Quiet = lead.Quiet, Question = lead.Question,
            Latest = chat.Select(s => s.Last).MaxBy(s => s.Pos).Text, At = all.Max(r => r.At),
            Acts = own.Acts.Contains("send") || !all.Any(r => r.Acts.Contains("send")) ? own.Acts : [.. own.Acts, "send"],
        };
    }

    public bool RefreshRoom()
    {
        if (latest.Session.State != SessionState.Queued) return false;
        Refresh();
        return true;
    }

    public void Cover(bool value)
    {
        covered = value;
        Refresh();
    }

    // Since when it owes a sign of life, and when its row says so (note 77). Every other wait already names its reason. A program or a door it
    // runs may rightly take longer, unless the runtime has looked at the programs and put the silence on record.
    (DateTimeOffset Since, DateTimeOffset Due)? Owes
    {
        get
        {
            var session = latest.Session;
            if (covered || session.ExitWait || session.State is not (SessionState.Starting or SessionState.Working or SessionState.Acting)) return null;
            var now = Runtime.Standing.Of(session);
            if (now is { Stalled: true, Since: { } silent }) return (silent, silent);
            if (now.Is != Stand.Progressing) return null;
            var sign = session.Vitals.Sign > session.Vitals.Since ? session.Vitals.Sign : session.Vitals.Since;
            return (sign, sign + (now.Reason is "act" or "door" ? ViewService.QuietAtWork : ViewService.QuietAfter));
        }
    }

    /// <summary>When the silence would begin to show, while it is unexplained and not yet showing.</summary>
    public DateTimeOffset? QuietDue => quiet ? null : Owes?.Due;

    /// <summary>Show or clear the silence at this time. True when the row changed.</summary>
    public bool Tick(DateTimeOffset now)
    {
        var next = Owes is { } owes && now >= owes.Due;
        if (next == quiet) return false;
        quiet = next;
        Refresh();
        return true;
    }

    void Refresh()
    {
        latest.Version++;
        painted = null;
    }

    Words? Wait(Session session, SessionFact.Waiting? limit, bool silent)
    {
        if (silent) return Quiet;
        if (session.ExitWait) return Words.ExitWait;
        if (limit is not null) return Words.Waiting(limit);
        if (session.State == SessionState.Starting && Runtime.Standing.Of(session).Reason == "outage")
            return new("views.outage");
        if (session.State is not (SessionState.WaitingOnPerson or SessionState.Queued)) return null;
        if (session.State != SessionState.Queued || !waiting.TryGetValue(session.Id, out var room))
            return new($"views.state.{session.State}");
        return Room(room);
    }

    static readonly Words Quiet = new("views.quiet");

    internal static Words Room(RoomWait room)
    {
        var scale = room.Reading == "memory" ? 1 << 20 : 1;
        string Number(double n) => (n / scale).ToString("0.##", CultureInfo.InvariantCulture);
        return new($"views.room.{room.Reading}", new Dictionary<string, string>
        {
            ["behind"] = room.Behind, ["available"] = Number(room.Available), ["need"] = Number(room.Need),
        });
    }

    (Row, Words?, bool) Compose()
    {
        var (session, version, at, source) = latest;
        var wait = session.ExitWait ? null : session.LimitWait;
        var silence = quiet ? Owes?.Since : null;
        var silent = silence is not null;
        // A reply can arrive a paint before the next turn. During that gap the agent owes the next move.
        var waitingOnPerson = session.State == SessionState.WaitingOnPerson && wait is null && !session.ExitWait;
        var answering = waitingOnPerson && session.Waiting is [var next, ..] && session.EntryAt(next).Kind == Entry.Answer;
        var reason = answering && !silent ? null : Wait(session, wait, silent);
        var state = answering ? SessionState.Working : session.State;
        var listening = waitingOnPerson && !answering;
        var team = listening && (waitingForTasks || awaiting || !session.Questions.IsEmpty || Runtime.Standing.Of(session).Is == Stand.Colleague);
        // A free conversation is open for another message after every reply. That alone asks for no decision.
        // An unfinished assignment still needs a handback. Explicit holds, approvals and team waits stand on their own.
        var replied = listening && !covered && !team && session.Why is null && session.Replied
            && Task is null && start is { Task: null, Parent: null };
        var section = session.State switch
        {
            _ when covered => SessionSection.NeedsYou,
            _ when replied => SessionSection.Earlier,
            _ when listening && !team => SessionSection.NeedsYou,
            SessionState.Done or SessionState.Failed or SessionState.Stopped => SessionSection.Earlier,
            _ => SessionSection.Active,
        };
        var asks = section == SessionSection.NeedsYou;
        // The one that waits for the person speaks for the whole, while the conversation has nothing to ask itself.
        var part = asks ? null : needs;
        if (part is not null) section = SessionSection.NeedsYou;
        var evidence = source with
        {
            Request = start, Close = close, Why = session.Why, Reason = session.Unfit is { } found ? Words.Needs(found) : null, Waiting = session.Limits.Wait,
            // What its last turn ran on may differ from the requested cast. A turn that has begun has yet to say.
            Ran = lastTurn,
            Requested = session.Asked, AttemptNumber = session.Attempt,
            Resolved = resolved, ProfileHash = hashes?.ProfileHash, GivenHash = hashes?.GivenHash,
            Opening = session.Resident ? session.Runs[^1] : null,
            LastSite = lastSite,
        };
        return (new($"session/{session.Id}", "session", version, new("views.session"), since, at, evidence)
        {
            Text = Navigation.Name ?? title ?? Team.TitleOf(start.Brief),
            Who = Voice.Name, Within = Task is null ? null : $"task/{Task}", Sessions = helpers.Count + theirs.Count == 0 ? null : [.. helpers, .. theirs],
            Groups = new(start.Place.Repository ?? chosen, start.Role) { Workspace = start.Place.Workspace, Room = start.Place.Room },
            Circle = start.Circle is { } circle ? $"session/{circle}" : null, Named = start.Circle is null && seats.Count == 0 ? null : session.Named,
            From = start.Origin is { } from ? End(from.Session, from) : null, Branches = branches.Count == 0 ? null : [.. branches],
            Navigation = Navigation,
            Latest = Last.Text,
            Children = handed,
            Question = asks && !covered && !Interrupted ? said : null,
            Section = section,
            Signal = section == SessionSection.NeedsYou ? Views.Signal.You : state switch
            {
                SessionState.Done => Views.Signal.Ok,
                SessionState.Failed => Views.Signal.Fail,
                SessionState.Starting or SessionState.Working or SessionState.Acting when reason is null => Views.Signal.Live,
                _ => Views.Signal.Rest,
            },
            Compaction = compaction,
            // Nobody asked for this stop, so the row itself says why. It is no failure: the work is kept and can go on.
            Detail = part is not null ? part.Words : replied ? new("views.state.Replied")
                : team ? new("views.state.WaitingOnTeam")
                : session is { State: SessionState.Stopped, Unfit: { } unfit } ? Words.Stopped(unfit)
                // A model that was asked to take over is not at work before it has started.
                : reason ?? (session.Shortening ? new("views.compact.running") : state == SessionState.Starting && relay is not null ? relay.Awaited : new($"views.state.{state}")),
            Until = wait?.Next,
            Quiet = silence,
            Limit = wait,
            Queue = [.. PendingInput.States(session).Select(input =>
            {
                var entry = session.EntryAt(input.Number);
                return new PendingInput(entry.N, Pending(entry), messages.Return(entry)?.Change ?? Words.Author(entry.Kind, entry.From, entry.Seat), input.State)
                    { Acts = SessionActs.Queued(session, entry.N), Files = entry.Files, Round = entry.Round };
            })],
            // Work goes out from a conversation of the person's own while its answer can still come back there.
            Acts = Direct && session.State is not (SessionState.Done or SessionState.Failed) ? [.. SessionActs.Offered(session, covered), "split"] : [.. SessionActs.Offered(session, covered)],
        }, team || replied ? null : reason, asks);
    }

    public IEnumerable<BoardBlocker> Blockers(IEnumerable<long> asks)
    {
        var asked = false;
        foreach (var ask in asks)
        {
            asked = true;
            yield return new(new("tasks.wait.ask"), $"ask/{ask}", null, null);
        }
        var (_, row, reason, person) = Header;
        if (reason is not null && !(person && asked))
            yield return new(reason, row.Id, person ? row.Evidence.Why : row.Limit?.Account, row.Until);
    }
}
