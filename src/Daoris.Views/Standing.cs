using System.Globalization;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Views;

/// <summary>Where a request stands, in one sentence that names who has it. Target is the row the person's decision is about:
/// the conversation that asked, or the task itself.</summary>
sealed record Standing(Words Words, Signal Signal, SessionSection Section = SessionSection.Active, string? Target = null,
    DateTimeOffset? Until = null, DateTimeOffset? Quiet = null, DateTimeOffset? RetryAt = null)
{
    static Standing Plainly(string key, Signal signal, SessionSection section = SessionSection.Active) => new(new($"views.now.{key}"), signal, section);
    static readonly Standing Done = Plainly("done", Signal.Ok, SessionSection.Earlier), Landed = Plainly("landed", Signal.Ok, SessionSection.Earlier),
        Abandoned = Plainly("abandoned", Signal.Rest, SessionSection.Earlier), Stopped = Plainly("stopped", Signal.Rest, SessionSection.Earlier),
        Paused = Plainly("paused", Signal.Rest), Unstarted = Plainly("unstarted", Signal.Rest), Starting = Plainly("starting", Signal.Live),
        Checking = Plainly("checking", Signal.Live), Finishing = Plainly("finishing", Signal.Live);

    static Words Now(string key, params (string Name, string Value)[] args) => new($"views.now.{key}", args.ToDictionary(a => a.Name, a => a.Value));
    static Words Who(string key, SessionHeader session) => Now(key, ("who", session.Voice.Name));
    static Standing You(Words words, string target) => new(words, Signal.You, SessionSection.NeedsYou, target);
    static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>One task by itself. Its agents come before its state: whoever of them waits for the person is what it waits for.</summary>
    public static Standing Of(BoardItem task, IReadOnlyList<SessionHeader> sessions, Func<string, string> title)
    {
        if (task.Holder is null && task.Status == "abandoned") return Abandoned;
        if (task.Holder is null && task.Status == "done") return task.Delivery == "landed" ? Landed : Done;
        if (task.Paused) return Paused;
        if (Asking(sessions) is { } asking) return asking;
        if (task.Halted) return Stopped;
        var id = $"task/{task.Id}";
        switch (task.Status)
        {
            case "person":
                var reader = task.Draft?.Reader is { } read ? sessions.FirstOrDefault(s => s.Id == read)?.Voice.Name ?? ModelVoice.Of(task.Draft.Ran) : "";
                return You(!task.Plain ? task.Undelivered is { } reason ? Now("undelivered", ("why", reason.Split('\n')[0])) : Now("person") : task.Draft?.Verdict is null ? Now("unread") : Now("changes", ("who", reader)), id);
            case "readyToLand":
                return You(Now(Ready(task)), id);
            case "staffing":
                return Board.Blockers(task, null).FirstOrDefault(b => b.Key == "tasks.wait.retry")?.Text is { } refusal
                    ? You(Now("cannotStart", ("why", refusal)), id) : Starting;
            case "ready":
                if (task.Delivery == "stopped") return Stopped;
                var why = sessions.LastOrDefault(s => s.Id == task.LastSession)?.Failed ?? task.Notes.FirstOrDefault(n => n.Action == WorkProtocol.Freed)?.Text;
                return why is null ? Unstarted : You(Now("failed", ("why", why)), id);
            case "waiting":
                return Awaiting(task, title);
            case "checking" when !task.Requirements.IsEmpty:
                return new(Now("checks", ("passed", Number(task.Requirements.Count(r => r.State == "passed"))),
                    ("total", Number(task.Requirements.Count))), Signal.Live);
            case "checking":
                return sessions.LastOrDefault(s => s.Start.ReadOnly && s.Row.Section == SessionSection.Active) is { } at ? At(at, "reading") : Checking;
            case "returning":
                return Finishing;
            default:
                var holder = sessions.FirstOrDefault(s => s.Id == task.Holder);
                // A lead keeps its task while its parts are out. Between its turns it is the parts that the request waits for.
                if (holder?.Current.State == SessionState.WaitingOnPerson && !task.WaitingFor.IsEmpty) return Awaiting(task, title);
                return holder is null ? Starting : At(holder, "working");
        }
    }

    /// <summary>What it means that a change waits to land: whether anything checked it, and whether Daoris has a command to land it with or the person
    /// merges it. A project that declares neither has it so by its own choice, and is told so (note 209).</summary>
    static string Ready(BoardItem task) => (task.Requirements.IsEmpty, task.Pin?.Hold == "missing") switch
    {
        (false, false) => "readyToLand",
        (false, true) => "readyToMerge",
        (true, false) => "uncheckedToLand",
        (true, true) => "uncheckedToMerge",
    };

    /// <summary>The one of these that waits for the person, a permission before an answer. None where nobody does.</summary>
    public static Standing? Asking(IReadOnlyList<SessionHeader> sessions) =>
        sessions.FirstOrDefault(s => s.Covered) is { } held ? You(Who("permission", held), $"session/{held.Id}")
        : sessions.FirstOrDefault(s => s.Asks) is { } asks ? You(Who(asks.Interrupted ? "interrupted" : "asks", asks), $"session/{asks.Id}") : null;

    static Standing Awaiting(BoardItem task, Func<string, string> title)
    {
        var parts = task.Children.Count(task.WaitingFor.Contains);
        return new(parts > 0 ? Now("parts", ("number", Number(parts))) : Now("waits", ("task", title(task.WaitingFor[0]))), Signal.Rest);
    }

    /// <summary>Its writer gives no sign of life, and nobody it works for has it in hand.</summary>
    public static Standing Stuck(BoardItem task, SessionHeader writer) => You(Who("stuck", writer), $"task/{task.Id}");

    // Every wait that is not the person's names its reason, so a request that stands still never reads as one that works.
    static Standing At(SessionHeader session, string busy)
    {
        var row = session.Row;
        if (row.Limit is { } limit) return new(Who("limit", session), Signal.Rest, Until: limit.Next);
        if (row.Quiet is { } since) return new(Who("quiet", session), Signal.Rest, Quiet: since);
        return session.Current switch
        {
            { ExitWait: true } or { State: SessionState.Queued } => new(row.Detail!, Signal.Rest),
            { State: SessionState.Starting } when row.Signal == Signal.Rest => new(row.Detail!, Signal.Rest),
            { State: SessionState.WaitingOnPerson } => new(Who("team", session), Signal.Rest),
            { State: SessionState.Stopping or SessionState.Stopped or SessionState.Done or SessionState.Failed } => Finishing,
            _ => new(Who(busy, session), Signal.Live),
        };
    }

    public bool Same(Standing? other) => other is not null && Signal == other.Signal && Section == other.Section && Target == other.Target
        && Until == other.Until && Quiet == other.Quiet && Words.Same(other.Words);
}
