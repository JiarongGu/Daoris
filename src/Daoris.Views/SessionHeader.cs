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
        ("move", new Verb.Move(), RuntimeProtocol.Move),
    ];

    public static string? Kind(string name) => all.FirstOrDefault(s => s.Name == name).Kind;

    internal static IEnumerable<string> Offered(Session session, bool covered)
    {
        var accepted = all.Where(act => Machine.Refusal(session, act.Verb) is null).Select(act => act.Name).ToArray();
        return !covered && accepted.Contains("send") ? accepted : accepted.Where(name => name is not ("send" or "interrupt"));
    }
}

/// <summary>The session list needs the latest fold even when its conversation is closed.
/// Keep the original request across attempts and the close across later outcomes.</summary>
sealed class SessionHeader(SessionFact.Requested start, DateTimeOffset since, IReadOnlyDictionary<string, RoomWait> waiting)
{
    (Session Session, long Version, DateTimeOffset At, Evidence Evidence) latest;
    SessionFact.Closed? close;
    Report.Ran? lastTurn;
    Cast? resolved;
    AttemptHashes? hashes;
    (Row Row, Words? Wait)? painted;
    bool covered;
    bool waitingForTasks;
    bool replyInTransit;
    string? task;

    public void SetTaskTitle(string? name)
    {
        task = name;
        Refresh();
    }

    public bool WaitForTasks(bool value)
    {
        if (waitingForTasks == value) return false;
        waitingForTasks = value;
        // A colleague can finish while the writer is still in the turn that asked.
        replyInTransit = !value;
        if (Current.State != SessionState.WaitingOnPerson) return false;
        Refresh();
        return true;
    }
    // The last real progress the record shows; readings of usage and fill are not progress.
    DateTimeOffset progress;
    bool quiet;

    public readonly LinkedListNode<string> Link = new(start.Session);
    public Session Current => latest.Session;
    public SessionNavigation Navigation { get; private set; } = new();

    public void Edit(NavigationEdit edit, long pos)
    {
        Navigation = Navigation.Apply(edit, pos);
        latest.Version = Math.Max(pos, latest.Version + 1);
        painted = null;
    }

    public void Observe(Observation read)
    {
        var (fact, version, seq, re, at) = read;
        var session = Session.FoldStatus(latest.Session, fact, seq);
        if (fact is SessionFact.TurnStarted or SessionFact.Taken ||
            fact is SessionFact.Became { State: SessionState.Working } && Current.State == SessionState.WaitingOnPerson)
            replyInTransit = false;
        Navigation = Navigation.Observe(read);
        latest = (session, Math.Max(version, latest.Version + 1), at, new(seq, re));
        if (fact is not (SessionFact.Used or SessionFact.AccountUsed or SessionFact.Filled)) (progress, quiet) = (at, false);
        if (fact is SessionFact.Opened opened) (hashes, resolved) = (opened.Hashes, opened.Resolved);
        if (fact is SessionFact.Closed closed) close = closed;
        if (fact is SessionFact.TurnStarted) lastTurn = null;
        if (fact is SessionFact.TurnEnded ended) lastTurn = ended.Ran;
        if (fact is SessionFact.RunOpened { Summary: null } run) resolved = run.Cast;
        if (fact is SessionFact.Moved move) resolved = move.To;
        painted = null;
    }

    // A burst of fragments can change the session many times before the next paint.
    // Read its preview and guards once for the version the person actually sees.
    (Row Row, Words? Wait) Header => painted ??= Compose();
    public Row Row => Header.Row;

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

    // Working and waiting on nothing: no act or colleague in flight, no question, no limit or exit.
    // Every other wait already names its reason, and an ended session is never quiet.
    static bool Unexplained(Session s) => s.State is SessionState.Starting or SessionState.Working or SessionState.Acting
        && s.Open.IsEmpty && s.Questions.IsEmpty && !s.ExitWait && s.LimitWait is null;

    /// <summary>When the silence would begin to show, while it is unexplained and not yet showing.</summary>
    public DateTimeOffset? QuietDue => !quiet && Unexplained(latest.Session) ? progress + ViewService.QuietAfter : null;

    /// <summary>Show or clear the silence at this time. True when the row changed.</summary>
    public bool Tick(DateTimeOffset now)
    {
        var next = Unexplained(latest.Session) && now - progress >= ViewService.QuietAfter;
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

    Words? Wait(Session session, SessionFact.Waiting? limit)
    {
        if (quiet && Unexplained(session)) return Quiet;
        if (session.ExitWait) return Words.ExitWait;
        if (limit is not null) return Words.Waiting(limit);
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

    (Row, Words?) Compose()
    {
        var (session, version, at, source) = latest;
        var wait = session.ExitWait ? null : session.LimitWait;
        var reason = Wait(session, wait);
        var team = session.State == SessionState.WaitingOnPerson && wait is null && !session.ExitWait
            && (waitingForTasks || replyInTransit || !session.Questions.IsEmpty);
        var evidence = source with
        {
            Request = start, Close = close, Why = session.Why, Waiting = session.Limits.Wait,
            // A result links to a closed session. Its last turn may differ from the requested cast.
            Ran = close is null ? null : lastTurn,
            Requested = session.Asked, AttemptNumber = session.Attempt,
            Resolved = resolved, ProfileHash = hashes?.ProfileHash, GivenHash = hashes?.GivenHash,
            Opening = session.Resident ? session.Runs[^1] : null,
        };
        return (new($"session/{session.Id}", "session", version, new("views.session"), since, at, evidence)
        {
            Text = Navigation.Name ?? task ?? WorkService.TitleOf(start.Brief),
            Navigation = Navigation,
            Latest = session.Entries.FindLast(e => e.Reference is null && !e.Pinned)?.Text,
            Section = session.State switch
            {
                SessionState.WaitingOnPerson when wait is null && !session.ExitWait && !team => SessionSection.NeedsYou,
                SessionState.Done or SessionState.Failed or SessionState.Stopped => SessionSection.Earlier,
                _ => SessionSection.Active,
            },
            Detail = team ? new("views.state.WaitingOnTeam") : reason ?? new($"views.state.{session.State}"),
            Until = wait?.Next,
            Quiet = quiet && Unexplained(session) ? progress : null,
            Limit = wait,
            Queue = [.. PendingInput.States(session).Select(input =>
            {
                var entry = session.EntryAt(input.Number);
                return new PendingInput(entry.N, entry.Text, Words.Author(entry.Kind, entry.From, entry.Seat), input.State);
            })],
            Acts = [.. SessionActs.Offered(session, covered)],
        }, team ? null : reason);
    }

    public IEnumerable<BoardBlocker> Blockers(IEnumerable<long> asks)
    {
        var asked = false;
        foreach (var ask in asks)
        {
            asked = true;
            yield return new(new("tasks.wait.ask"), $"ask/{ask}", null, null);
        }
        var (row, reason) = Header;
        var person = row.Section == SessionSection.NeedsYou;
        if (reason is not null && !(person && asked))
            yield return new(reason, row.Id, person ? row.Evidence.Why : row.Limit?.Account, row.Until);
    }
}
