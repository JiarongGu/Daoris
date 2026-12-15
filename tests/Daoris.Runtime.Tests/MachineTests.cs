using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Kernel;
using Xunit;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime.Tests;

public sealed class MachineTests
{
    static readonly SessionFact.ActIntended Intent = new("s", new(1, 1, "a"), ActClass.Door, Session.HandBack, "built", Catch.Decided),
        Own = new("s", new(1, 1, "o"), ActClass.Run, null, "make test", Catch.Decided);

    // Supply group proof only when the machine requests a close.
    public static Machine.Step ThroughClose(Session s, Verb? held, object input, WindowBudget? budget = null, WorkTake take = WorkTake.None,
        bool midTurn = false, bool closing = false, int retries = 1)
    {
        var step = Machine.On(s, held, input, midTurn, budget: budget, closing: closing, take: take);
        if (step.Then.OfType<Do.Close>().SingleOrDefault() is not { } close) return step;
        var current = step.After(s);
        var end = (input as Input.FromRun)?.What as Report.RunEnded;
        var proof = new Input.Settled(current.Resident ? current.Run : current.Run + 1, closing ? new() : close, end, retries);
        if (step.Then.Any(a => a is Do.GiveBack or Do.Reply)) take = WorkTake.None;
        var settled = Machine.On(current, step.VerbAnswer is null ? held : null, proof, budget: budget, take: take);
        return new([.. step.Written, .. settled.Written], [.. step.Then.Remove(close), .. settled.Then]);
    }

    /// <summary>A row: the session's state and what else it holds (an input waiting, a result handed back, a turn running, a second run or attempt, the verb in
    /// hand, the door's act `a` or the provider's own act `o` open), what happens, the state it comes to, and what is written, then, after the slash, what
    /// the runtime carries out.</summary>
    [Theory]
    [InlineData("WaitingOnPerson", "say", "WaitingOnPerson", "context.entry / notify answer")]
    [InlineData("WaitingOnPerson waiting", "wake", "Working", "turn.started:2 session.state / turn:2")]
    [InlineData("WaitingOnPerson closing waiting", "wake", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson closing", "reset", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson", "reset", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson limited", "wrong reset text", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson", "move at limit", "WaitingOnPerson", "/ refuse: it is not waiting at a limit")]
    [InlineData("WaitingOnPerson limited reset closing", "move at limit", "WaitingOnPerson", "/ refuse: its wait already accepted a wake")]
    [InlineData("WaitingOnPerson limited message", "stop at limit", "WaitingOnPerson", "/ refuse: its wait already accepted a wake")]
    [InlineData("WaitingOnPerson limited waiting", "wake", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson limited waiting", "say missed", "WaitingOnPerson", "context.deferred run.closed / leave notify")]
    [InlineData("WaitingOnPerson limited waiting", "park", "WaitingOnPerson", "run.closed / leave")]
    [InlineData("WaitingOnPerson limited role", "work", "WaitingOnPerson", "/ returnoffer pause")]
    [InlineData("WaitingOnPerson limited child", "returned", "WaitingOnPerson", "act.outcome:done /")]
    [InlineData("WaitingOnPerson limited asking", "reply", "WaitingOnPerson", "session.answered /")]
    [InlineData("WaitingOnPerson limited", "died", "WaitingOnPerson", "run.closed / leave")]
    [InlineData("WaitingOnPerson limited offered", "died", "WaitingOnPerson", "run.closed / leave notify")]
    [InlineData("WaitingOnPerson limited taking", "take withdrawn", "WaitingOnPerson", "session.state / giveback")]
    [InlineData("WaitingOnPerson limited taking cold", "take withdrawn", "WaitingOnPerson", "session.state / giveback release")]
    [InlineData("WaitingOnPerson limited taking cold serves", "take withdrawn", "WaitingOnPerson", "session.state / giveback")]
    [InlineData("WaitingOnPerson limited taking lost-question waiting", "wake", "WaitingOnPerson", "run.closed / leave notify")]
    [InlineData("WaitingOnPerson limited taking lost-question", "died", "WaitingOnPerson", "run.closed / release")]
    [InlineData("Working taking", "work", "Working", "/ returnoffer")]
    [InlineData("WaitingOnPerson limited taking moving", "take withdrawn", "Starting", "/ giveback")]
    [InlineData("WaitingOnPerson limited taking moving cold role", "stop", "Stopped", "session.state / reply:work.interrupted@1 release answer")]
    [InlineData("WaitingOnPerson closing", "park", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson cold waiting", "wake", "Starting", "session.state / admit")]
    [InlineData("WaitingOnPerson", "park", "WaitingOnPerson", "run.closed / leave")]
    [InlineData("WaitingOnPerson", "old park", "WaitingOnPerson", "/")]
    [InlineData("WaitingOnPerson waiting", "park", "WaitingOnPerson", "/")]
    [InlineData("Stopped holding-stop asking", "routed", "Stopped", "/")]
    [InlineData("WaitingOnPerson asking", "reply", "WaitingOnPerson", "session.answered / notify")]
    [InlineData("Working asking", "reply", "Working", "session.answered /")]
    [InlineData("Done", "reply", "Done", "/")]
    [InlineData("Done asking", "reply", "Done", "/")]
    [InlineData("Working", "reply", "Working", "/")]
    [InlineData("WaitingOnPerson child", "returned", "WaitingOnPerson", "act.outcome:done / notify")]
    [InlineData("Working child", "child failed", "Working", "act.outcome:refused /")]
    [InlineData("Stopped cold holding-stop child", "returned", "Stopped", "act.outcome:done / release answer")]
    [InlineData("Queued cold child taking", "stop", "Stopped", "session.state / reply:work.interrupted@1 leave")]
    [InlineData("Queued cold helper taking", "parent ended", "Failed", "session.closed session.state / reply:work.interrupted@1 release")]
    [InlineData("Starting taking role", "fault", "Failed", "session.closed session.state / giveback release")]
    [InlineData("WaitingOnPerson cold taking a-open", "outcome", "Done", "act.outcome:done session.closed session.state / reply:work.interrupted@1 release")]
    [InlineData("Starting cold taking role", "stop", "Stopped", "session.state / giveback release answer")]
    [InlineData("Queued cold taking", "take withdrawn", "WaitingOnPerson", "session.state / giveback leave")]
    [InlineData("Queued cold taking waiting", "take withdrawn", "WaitingOnPerson", "session.state / giveback leave notify")]
    [InlineData("Queued cold taking lost", "admitted", "WaitingOnPerson", "session.state / giveback leave")]
    [InlineData("Starting cold taking withdrawn", "admitted", "WaitingOnPerson", "session.state / leave")]
    [InlineData("Working taking", "take withdrawn", "Working", "/ giveback interrupt:1")]
    [InlineData("Working helper taking lost", "before turn", "WaitingOnPerson", "turn.ended session.state / giveback")]
    [InlineData("Working taking summary waiting", "take withdrawn", "WaitingOnPerson", "turn.ended context.trimmed session.state run.closed / giveback leave notify")]
    [InlineData("Working taking summary", "stop", "Stopped", "session.state / reply:work.interrupted@1 interrupt:1")]
    [InlineData("WaitingOnPerson cold serves", "stop", "Stopped", "session.state / drain release answer")]
    [InlineData("Working asking holding-interrupt", "overdue", "WaitingOnPerson", "turn.ended run.closed session.state / answer leave")]
    [InlineData("Working taking", "turn ended", "WaitingOnPerson", "turn.ended session.state / reply:work.answer@1")]
    [InlineData("Working taking", "overflow", "WaitingOnPerson", "turn.ended session.state / reply:work.interrupted@1")]
    [InlineData("Working taking waiting", "died", "Starting", "turn.ended run.closed session.state / reply:work.interrupted@1 leave backoff:1,1")]
    [InlineData("Working taking lost", "turn ended", "WaitingOnPerson", "turn.ended session.state / giveback")]
    [InlineData("WaitingOnPerson", "work", "Working", "context.entry turn.started:3 session.state / turn:3")]
    [InlineData("WaitingOnPerson small-window", "work", "Failed", "context.entry run.closed session.closed session.state / reply:work.interrupted@1 release")]
    [InlineData("WaitingOnPerson cold", "work", "Starting", "context.entry session.state / admit")]
    [InlineData("WaitingOnPerson closing", "work", "WaitingOnPerson", "/ giveback")]
    [InlineData("WaitingOnPerson cold role", "work", "WaitingOnPerson", "/ reserve")]
    [InlineData("WaitingOnPerson cold role", "full", "WaitingOnPerson", "/ giveback pause")]
    [InlineData("WaitingOnPerson cold role", "reserved", "Starting", "context.entry session.state / admit")]
    [InlineData("WaitingOnPerson waiting", "work", "Working", "turn.started:2 session.state / giveback turn:2")]
    [InlineData("Stopped role", "work", "Stopped", "/ giveback")]
    [InlineData("Stopped cold holding-stop child", "take withdrawn", "Stopped", "/")]
    [InlineData("Failed", "take withdrawn", "Failed", "/")]
    [InlineData("Done", "take withdrawn", "Done", "/")]
    [InlineData("Stopped turning holding-stop", "take withdrawn", "Stopped", "/")]
    [InlineData("Done", "returned", "Done", "/")]
    [InlineData("Working a-open", "returned", "Working", "/")]
    [InlineData("Working helper", "parent ended", "Failed", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Done helper", "parent ended", "Done", "/")]
    [InlineData("Failed helper", "close failed", "Failed", "/")]
    [InlineData("Done helper closed", "fault", "Done", "/")]
    [InlineData("Done helper closed", "unprepared", "Done", "/")]
    [InlineData("Done helper closed cold", "close failed", "Done", "/")]
    [InlineData("Working", "say", "Working", "context.entry / answer")]
    [InlineData("Working", "say mid-turn", "Working", "context.entry>1 / say:1 answer")]
    [InlineData("WaitingOnPerson", "say missed", "Working", "context.deferred turn.started:3 session.state / turn:3")]
    [InlineData("Working", "unknown miss", "Failed", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working", "second miss", "Failed", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working", "interrupt", "Working", "/ interrupt:1")]
    [InlineData("WaitingOnPerson", "interrupt", "WaitingOnPerson", "/ refuse: no turn of it is running")]
    [InlineData("Working", "stop", "Stopped", "session.state / interrupt:1")]
    [InlineData("WaitingOnPerson", "stop", "Stopped", "session.state run.closed / release answer")]
    [InlineData("Queued", "stop", "Stopped", "session.state / release answer")]
    [InlineData("Starting", "stop", "Stopped", "session.state / release answer")]
    [InlineData("Starting after-cut", "stop", "Stopped", "session.state / release answer")]
    [InlineData("Working helper cold between after-cut continuing", "stop", "Stopped", "session.state / release answer")]
    [InlineData("Acting helper cold between after-cut continuing", "stop", "Stopped", "session.state / release answer")]
    [InlineData("Working handed-back", "stop", "Working", "/ refuse: it has already handed back")]
    [InlineData("Acting a-open", "stop", "Acting", "/ refuse: it is handing back")]
    [InlineData("Acting a-open", "interrupt", "Acting", "/ refuse: it is handing back")]
    [InlineData("Acting a-open waiting", "turn ended", "WaitingOnPerson", "turn.ended session.state /")]
    [InlineData("WaitingOnPerson a-open waiting", "door refused", "WaitingOnPerson", "act.outcome:refused / notify")]
    [InlineData("WaitingOnPerson a-open waiting", "outcome", "Done", "act.outcome:done run.closed session.closed session.state / release")]
    [InlineData("Stopped", "resume", "Stopped", "/ prepare:2")]
    [InlineData("Stopped a-open", "resume", "Stopped", "/ refuse: a door of its last attempt is still open")]
    [InlineData("WaitingOnPerson", "resume", "WaitingOnPerson", "/ refuse: it is not stopped")]
    [InlineData("Stopped", "say", "Stopped", "/ refuse: it is stopped")]
    [InlineData("Done", "say", "Done", "/ refuse: it is done")]
    [InlineData("Failed", "stop", "Failed", "/ refuse: it failed")]
    [InlineData("none", "say", "none", "/ refuse: it names no session of the runtime's")]
    [InlineData("requested", "prepared", "Starting", "session.opened context.entry context.entry session.state / admit")]
    [InlineData("Queued", "prepared", "Queued", "session.opened / admit")]
    [InlineData("Stopped holding-resume", "prepared", "Starting", "session.opened session.state / answer admit")]
    [InlineData("Stopped holding-resume", "unprepared", "Stopped", "/ refuse: it is not prepared: busy")]
    [InlineData("requested", "unprepared", "Failed", "session.closed session.state / release")]
    [InlineData("Starting", "admission waits", "Queued", "session.state /")]
    [InlineData("Queued", "admitted", "Starting", "session.state / open")]
    [InlineData("Queued second-attempt", "an earlier attempt's admission", "Queued", "/")]
    [InlineData("Stopped", "admitted", "Stopped", "/")]
    [InlineData("Starting waiting", "run opened", "Working", "run.opened turn.started:2 session.state / turn:2")]
    [InlineData("Starting", "run opened", "WaitingOnPerson", "run.opened session.state /")]
    [InlineData("Starting waiting", "no summary", "Starting", "context.trimmed / open")]
    [InlineData("Starting waiting", "summary died opening", "Starting", "context.trimmed run.closed / open")]
    [InlineData("Starting waiting", "summary exit unconfirmed", "Starting", "context.trimmed run.closed / open")]
    [InlineData("Starting", "text", "Failed", "session.closed session.state / release")]
    [InlineData("Working", "text", "Working", "context.entry /")]
    [InlineData("Working", "intent", "Acting", "act.intent session.state / publish")]
    [InlineData("Stopped holding-stop", "intent", "Stopped", "act.intent act.cutoff /")]
    [InlineData("Stopped turning holding-stop", "intent", "Stopped", "act.intent act.cutoff /")]
    [InlineData("Acting a-open", "outcome", "Working", "act.outcome:done session.state / result")]
    [InlineData("Acting a-open o-open", "outcome", "Acting", "act.outcome:done / result")]
    [InlineData("Stopped turning holding-stop", "seen intent", "Stopped", "act.intent /")]
    [InlineData("Stopped turning holding-stop o-open", "done", "Stopped", "act.outcome:done /")]
    [InlineData("Stopped turning holding-stop", "interrupted", "Stopped", "turn.ended run.closed / release answer")]
    [InlineData("Working", "seen intent", "Acting", "act.intent session.state /")]
    [InlineData("Acting o-open", "allowed", "Acting", "/ decide:allow")]
    [InlineData("Stopped turning holding-stop o-open", "allowed", "Stopped", "/")]
    [InlineData("Acting o-open", "withdrawn", "Acting", "/")]
    [InlineData("Acting a-open o-open holding-interrupt", "turn ended", "WaitingOnPerson", "turn.ended act.cutoff session.state / answer")]
    [InlineData("Acting o-open", "refused", "Working", "act.outcome:refused session.state / decide:refuse")]
    [InlineData("Acting o-open", "done", "Working", "act.outcome:done session.state /")]
    [InlineData("Stopped holding-stop o-open", "run closed", "Stopped", "run.closed act.cutoff / release answer")]
    [InlineData("Stopped holding-stop a-open o-open", "run closed", "Stopped", "run.closed act.cutoff / leave answer")]
    [InlineData("Stopped a-open", "outcome", "Done", "act.outcome:done session.closed session.state / release")]
    [InlineData("Working second-run a-open", "outcome", "Working", "act.outcome:done /")]
    [InlineData("Acting o-open holding-interrupt", "fault", "Failed", "turn.ended run.closed act.cutoff session.closed session.state / release refuse: it failed")]
    [InlineData("Working handed-back", "turn ended", "Done", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working handed-back holding-interrupt", "overdue", "Done", "turn.ended run.closed session.closed session.state / answer release")]
    [InlineData("Stopped turning handed-back holding-stop", "turn ended", "Done", "turn.ended run.closed session.closed session.state / release refuse: it has already handed back")]
    [InlineData("Working waiting holding-interrupt", "turn ended", "Working", "turn.ended turn.started:2 / turn:2 answer")]
    [InlineData("Working holding-interrupt", "turn ended", "WaitingOnPerson", "turn.ended session.state / answer")]
    [InlineData("Working", "turn ended", "WaitingOnPerson", "turn.ended session.state /")]
    [InlineData("Working", "limited", "WaitingOnPerson", "turn.ended session.waiting session.state /")]
    [InlineData("Working taking", "limited", "WaitingOnPerson", "turn.ended session.waiting session.state /")]
    [InlineData("Working taking summary", "limited", "Starting", "turn.ended context.trimmed session.state run.closed / open")]
    [InlineData("Stopped turning holding-stop", "limited", "Stopped", "turn.ended run.closed / release answer")]
    [InlineData("Working handed-back", "limited", "Done", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working", "overflow", "WaitingOnPerson", "turn.ended session.state /")]
    [InlineData("Working", "providerFailed", "WaitingOnPerson", "turn.ended session.state /")]
    [InlineData("Working holding-interrupt", "interrupted", "WaitingOnPerson", "turn.ended session.state / answer")]
    [InlineData("Working helper", "turn ended", "Done", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working helper said", "turn ended", "Done", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working helper", "limited", "WaitingOnPerson", "turn.ended session.waiting session.state /")]
    [InlineData("Working helper stop-on-limit", "limited", "Failed", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("WaitingOnPerson helper limited", "stop at limit", "Failed", "session.limit.changed run.closed session.closed session.state / answer release")]
    [InlineData("Working helper", "overflow", "Failed", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Acting helper o-open", "providerFailed", "Failed", "turn.ended act.cutoff run.closed session.closed session.state / release")]
    [InlineData("Working helper message holding-interrupt", "interrupted", "Working", "turn.ended turn.started:3 / turn:3 answer")]
    [InlineData("Working helper offered holding-interrupt", "interrupted", "WaitingOnPerson", "turn.ended session.state / answer")]
    [InlineData("Working helper holding-interrupt", "interrupted", "WaitingOnPerson", "turn.ended session.state / answer")]
    [InlineData("WaitingOnPerson helper interrupted a-open other-door", "outcome", "Failed", "act.outcome:done run.closed session.closed session.state / release")]
    [InlineData("Working helper taking", "interrupted", "Failed", "turn.ended run.closed session.closed session.state / reply:work.interrupted@1 release")]
    [InlineData("Working helper taking withdrawn", "interrupted", "WaitingOnPerson", "turn.ended session.state /")]
    [InlineData("Working helper waiting", "limited", "WaitingOnPerson", "turn.ended session.waiting session.state /")]
    [InlineData("WaitingOnPerson helper yielded a-open", "door refused", "Done", "act.outcome:refused run.closed session.closed session.state / release")]
    [InlineData("WaitingOnPerson helper yielded a-open other-door", "door refused", "Done", "act.outcome:refused run.closed session.closed session.state / release")]
    [InlineData("Working helper waiting", "turn ended", "Working", "turn.ended turn.started:2 / turn:2")]
    [InlineData("Working helper asking", "turn ended", "WaitingOnPerson", "turn.ended session.state /")]
    [InlineData("Working helper offered", "offer taken after yield", "Done", "context.taken run.closed session.closed session.state / release")]
    [InlineData("Done handed-back offered", "offer taken", "Done", "context.taken /")]
    [InlineData("Stopped turning waiting holding-stop", "turn ended", "Stopped", "turn.ended run.closed / release answer")]
    [InlineData("Stopped holding-stop", "turn ended", "Stopped", "/")]
    [InlineData("Done handed-back", "turn ended", "Done", "/")]
    [InlineData("Stopped holding-stop", "run closed", "Stopped", "run.closed / release answer")]
    [InlineData("Done", "run closed", "Done", "run.closed / release")]
    [InlineData("WaitingOnPerson", "run closed", "Failed", "run.closed session.closed session.state / release")]
    [InlineData("Stopped turning holding-stop", "died", "Stopped", "turn.ended run.closed / release answer")]
    [InlineData("Acting o-open a-open", "died", "Starting", "turn.ended run.closed act.cutoff session.state / leave backoff:1,1")]
    [InlineData("Working holding-interrupt", "died", "WaitingOnPerson", "turn.ended run.closed session.state / answer release")]
    [InlineData("Working handed-back", "died", "Done", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working", "died exhausted", "Failed", "turn.ended run.closed session.closed session.state / release")]
    [InlineData("Working", "exit unconfirmed", "Starting", "turn.ended run.closed session.state / leave backoff:1,1")]
    [InlineData("Working taking summary", "exit unconfirmed", "Starting", "turn.ended context.trimmed session.state run.closed / open")]
    [InlineData("WaitingOnPerson limited moving", "exit unconfirmed", "Starting", "run.closed / leave prepare:2")]
    [InlineData("WaitingOnPerson limited", "exit unconfirmed", "WaitingOnPerson", "run.closed / leave")]
    [InlineData("WaitingOnPerson closing", "exit unconfirmed", "WaitingOnPerson", "run.closed / leave")]
    [InlineData("Stopped holding-stop", "exit unconfirmed", "Stopped", "run.closed / release answer")]
    [InlineData("Working waiting holding-interrupt", "exit unconfirmed", "Starting", "turn.ended run.closed session.state / answer leave admit")]
    [InlineData("Working taking", "exit unconfirmed", "Starting", "turn.ended run.closed session.state / reply:work.interrupted@1 leave backoff:1,1")]
    [InlineData("Starting after-cut", "backoff ended", "Starting", "context.entry / admit")]
    [InlineData("Starting continuing", "run opened", "Working", "run.opened turn.started:3 session.state / turn:3")]
    [InlineData("WaitingOnPerson cold", "say", "WaitingOnPerson", "context.entry / answer prepare:2")]
    [InlineData("WaitingOnPerson cold a-open other-door", "say", "Starting", "context.entry session.state / answer admit")]
    [InlineData("WaitingOnPerson cold a-open", "say", "WaitingOnPerson", "context.entry / answer")]
    [InlineData("WaitingOnPerson cold a-open waiting", "door refused", "Starting", "act.outcome:refused session.state / admit")]
    [InlineData("WaitingOnPerson cold waiting", "helper started", "Starting", "session.requested session.state / start admit")]
    [InlineData("WaitingOnPerson cold a-open", "door refused", "WaitingOnPerson", "act.outcome:refused / release")]
    [InlineData("Working second-run", "fault", "Working", "/")]
    [InlineData("Working waiting holding-interrupt", "overdue", "Starting", "turn.ended run.closed session.state / answer leave admit")]
    [InlineData("Working offered holding-interrupt", "overdue", "Starting", "turn.ended run.closed session.state / answer leave admit")]
    [InlineData("Acting a-open waiting holding-interrupt", "overdue", "WaitingOnPerson", "turn.ended run.closed session.state / answer leave")]
    [InlineData("Working holding-interrupt", "previous turn overdue", "Working", "/")]
    [InlineData("Acting streaming o-open holding-interrupt", "overdue", "WaitingOnPerson", "context.entry:partial=still working turn.ended act.cutoff run.closed session.state / answer release")]
    [InlineData("Stopped turning streaming holding-stop", "overdue", "Stopped", "context.entry:partial=still working turn.ended run.closed / release answer")]
    [InlineData("Stopped turning holding-stop", "overdue", "Stopped", "turn.ended run.closed / release answer")]
    [InlineData("Stopped holding-stop", "overdue", "Stopped", "/")]
    public void Each_input_takes_a_session_from_its_state_to_the_next_writing_and_carrying_out_what_its_row_says(string state, string happened, string next,
        string written)
    {
        var words = state.Split(' ');
        SessionState? at = words[0] is "none" or "requested" ? null : Enum.Parse<SessionState>(words[0]);
        var resident = !words.Contains("cold") && (at is Working or Acting or WaitingOnPerson or Done || words.Contains("holding-stop"));
        var session = at is not { } now ? null : new Session("s")
        {
            State = now, Attempt = words.Contains("second-attempt") ? 2 : 1, Resident = resident,
            Parent = words.Contains("helper") ? new("parent", Intent.Act) : null,
            Limits = new(words.Contains("stop-on-limit") || happened == "helper started" ? [LimitStep.Stop] : null),
            Run = words.Contains("second-run") ? 2 : resident || words.Contains("after-cut") || words.Contains("cold") ? 1 : 0,
            Turn = 1, Turning = now is Working or Acting && !words.Contains("between") || words.Contains("turning"), Role = "builder", Place = new Place("w"),
            Entries = [new Entry(1, Entry.Instructions, ""), new Entry(2, Entry.Brief, "build it")],
            Waiting = words.Contains("waiting") ? [2] : [], Result = words.Contains("handed-back") ? "built" : null,
            Open = new[] { words.Contains("other-door") ? Intent with { Door = "build" } : Intent, Own }
                .Where(i => words.Contains($"{i.Act.Id}-open")).ToImmutableDictionary(i => i.Act, i => new OpenAct(6, i)),
        };
        if (state == "requested") session = Session.Fold(null, new SessionFact.Requested("s", "builder", new Place("w"), "build it", null));
        if (words.Contains("child"))
            session = session! with { Open = session.Open.Add(Intent.Act, new(6, Intent with { Door = Session.HelperStart }, "child")) };
        if (happened == "helper started")
            session = Session.Fold(session, Intent with { Door = Session.HelperStart, Input = """{"brief":"review"}""" });
        if (words.Contains("offered") || happened is "say missed" or "second miss")
            session = Session.Fold(session, new SessionFact.Entered("s", new Entry(3, Entry.Message, "again"), 1));
        if (words.Contains("message")) session = Session.Fold(session, new SessionFact.Entered("s", new(3, Entry.Message, "finish")));
        if (words.Contains("asking")) session = session! with { Questions = session.Questions.Add(1, new("ready?", default, "builder", null)) };
        if (words.Contains("yielded") || happened == "offer taken after yield")
            session = Session.Fold(session, new SessionFact.TurnEnded("s", 1, 1, null, "yielded"));
        if (happened == "offer taken after yield") session = Session.Fold(session, new SessionFact.Became("s", WaitingOnPerson));
        if (words.Contains("interrupted")) session = Session.Fold(session, new SessionFact.TurnEnded("s", 1, 1, null, "interrupted"));
        if (words.Contains("closed")) session = Session.Fold(session, new SessionFact.Closed("s", "built"), 8);
        if (words.Contains("taking"))
        {
            session = Session.Fold(session, new SessionFact.Entered("s", new(3, Entry.Said, "old text")));
            session = Session.Fold(session, new SessionFact.Entered("s", new(4, Entry.Question, "check")));
            if (words.Contains("summary"))
                session = Session.Fold(session, new SessionFact.RunOpened("s", 1, new("recap"), null, Opening.Cold, Seeding.Native, [], 100, 0) { Summary = new(90, 0, 80, null) });
            else if (session.Turning || words.Contains("limited")) session = Session.Fold(session, new SessionFact.TurnStarted("s", 1, 1, 4));
        }
        var change = new Verb.ChangeLimit([LimitStep.Agent]);
        var decision = new Input.LimitDecided(change, new(new("s", new("p"), new("q"), LimitStep.Agent, false, []), null));
        if (words.Contains("limited"))
        {
            var work = session! with { State = Working, Turning = true, Resident = true };
            session = Machine.On(work, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, 1, null, "limited"))).After(work);
            if (!resident) session = Session.Fold(session, new SessionFact.RunClosed("s", 1, "parked", RunCause.Runtime));
            if (words.Contains("lost-question"))
                session = Machine.On(session, null, new Input.Withdrawn(), take: WorkTake.Lost).After(session);
            if (words.Contains("reset")) session = Machine.On(session, null, new Input.Reset(1, 1, "continue")).After(session);
            if (words.Contains("moving")) session = Machine.On(session, change, decision, take: WorkTake.Role).After(session);
        }
        if (words.Contains("serves")) session = Session.Fold(session, new SessionFact.Opened("s", 1, "builder", new(), null, 7, true));
        if (words.Contains("said"))
            foreach (var text in new[] { "draft", "reviewed", "after" })
                session = Session.Fold(session, new SessionFact.Entered("s", new(session!.Entries.Count + 1, text == "after" ? Entry.Thought : Entry.Said, text)));
        if (happened == "second miss") session = Session.Fold(session, new SessionFact.Deferred("s", 3));
        if (at == Queued) session = Session.Fold(session, new SessionFact.Became("s", Queued), 4);
        if (words.Contains("continuing")) session = Session.Fold(session, new SessionFact.Entered("s", new Entry(3, "continue", "continue")));
        if (words.Contains("after-cut")) session = Rig.Fold(session!, new SessionFact.TurnEnded("s", 1, 1, null, "cut"),
            new SessionFact.RunClosed("s", 1, "fell", RunCause.Death));
        if (words.Contains("streaming"))
            foreach (var part in new[] { "still ", "working" }) session = Session.Fold(session, new SessionFact.Streamed("s", part));
        Verb? held = words.Contains("holding-stop") ? new Verb.Stop() : words.Contains("holding-interrupt") ? new Verb.Interrupt()
            : words.Contains("holding-resume") ? new Verb.Resume() : null;
        object what = happened switch
        {
            "say" or "say mid-turn" => new Verb.Say("and test it"),
            "wake" => new Input.Wake(),
            "reset" or "wrong reset text" => new Input.Reset(1, 1, happened == "reset" ? "continue" : "Continue"),
            "routed" => new Input.Routed(1, new Message(RuntimeService.WorkAsk, "builder") { Request = true }),
            "reply" => new Input.Reply(1, RuntimeService.WorkAnswer, "ready"),
            "parent ended" => new Input.ParentEnded(),
            "take withdrawn" => new Input.Withdrawn(),
            "before turn" => Machine.BeforeTurn(WorkTake.Lost)!,
            "work" or "full" or "reserved" => new Input.Offer("check", happened == "work" ? null : happened == "reserved"),
            "close failed" => new Input.Failed("fell"),
            "returned" or "child failed" => new Input.Returned(Intent.Act, happened == "returned" ? new("child", "built") : new("child", Failed: "limited"), 8),
            "park" or "old park" => new Input.Park(1, happened == "park" ? 1 : 0),
            "interrupt" => new Verb.Interrupt(),
            "stop" => new Verb.Stop(),
            "stop at limit" => new Verb.ChangeLimit([LimitStep.Stop]),
            "move at limit" => decision,
            "resume" => new Verb.Resume(),
            "prepared" => new Input.Prepared(new SessionFact.Opened("s", session!.Attempt + 1, "builder", new Place("w"), null, 7)),
            "unprepared" => new Input.Unprepared("busy"),
            "backoff ended" => new Input.Retry(1, 1),
            "no summary" or "summary died opening" or "summary exit unconfirmed" => new Input.NoSummary(new(90, 5, 80, null), new("recap"), "missing",
                happened == "no summary" ? null : 1),
            "admission waits" => new Input.Admission(session!.Attempt, Given: false),
            "admitted" => new Input.Admission(session!.Attempt, Given: true),
            "an earlier attempt's admission" => new Input.Admission(session!.Attempt - 1, Given: true),
            "allowed" => new Input.Published(Own.Act, new(7, null, null, null, null)),
            "withdrawn" => new Input.Published(Own.Act, new(7, null, Kinds.Ended, null, null)),
            "refused" => new Input.Published(Own.Act, new(7, null, Kinds.Refused, "denied by rule 7", null)),
            "door refused" => new Input.Published(Intent.Act, new(7, null, Kinds.Refused, "denied by rule 7", null)),
            "outcome" => new Input.Published(Intent.Act, new(7, new Stored(8, 1, default, new Message(RuntimeService.Done, "s")), null, null, null)),
            "helper started" => new Input.Published(Intent.Act, new(7, new Stored(8, 1, default, new Message(RuntimeService.Done, "s") { Text = "7" }), null, null, null)),
            _ => new Input.FromRun(1, happened switch
            {
                "run opened" => new SessionFact.RunOpened("s", 1, new Cast("p"), "m", Opening.Cold, Seeding.Native, [], 100, 0),
                "text" => new Report.Text(1, "it is built"),
                "offer taken" or "offer taken after yield" => new SessionFact.Taken("s", 3),
                "say missed" or "unknown miss" or "second miss" => new SessionFact.Deferred("s", 3),
                "intent" => Intent,
                "seen intent" => Own with { Caught = Catch.Seen },
                "done" => new Report.ActDone(Own.Act, "it ran"),
                "turn ended" => new SessionFact.TurnEnded("s", 1, 1, new Report.Ran(1, "p", null, null, null), "yielded"),
                "limited" or "overflow" or "providerFailed" or "interrupted" => new SessionFact.TurnEnded("s", 1, 1, null, happened),
                "fault" => new Input.Failed("fell"),
                "overdue" => new Input.Overdue(new SessionFact.TurnEnded("s", 1, 1, null, "interrupted")),
                "previous turn overdue" => new Input.Overdue(new SessionFact.TurnEnded("s", 1, 0, null, "interrupted")),
                _ => new Report.RunEnded("fell", happened == "exit unconfirmed" ? null : 0),
            }),
        };

        var take = words.Contains("withdrawn") || words.Contains("lost-question") ? WorkTake.None : words.Contains("lost") ? WorkTake.Lost : words.Contains("role") ? WorkTake.Role
            : words.Contains("taking") || what is Input.Offer ? WorkTake.Direct : WorkTake.None;
        var budget = words.Contains("summary") || words.Contains("small-window")
            ? new WindowBudget(words.Contains("small-window") ? 1 : 100, Seeding.Native, 80, 1, 10) : null;
        var step = session is null ? Machine.On(null, held, what) :
            ThroughClose(session, what as Verb ?? held, what, budget, take, happened == "say mid-turn", words.Contains("closing"),
                happened == "died exhausted" ? 0 : 1);

        var after = step.Written.Aggregate(session, (s, fact) => Session.Fold(s, fact));
        if (words.Contains("helper") && happened == "interrupted" && (words.Contains("offered") || words.Contains("message")))
        {
            var running = words.Contains("offered") ? Machine.On(after, null, new Input.FromRun(1, new SessionFact.Deferred("s", 3))).After(after!) : after!;
            Assert.Equal(Done, ThroughClose(running, null, new Input.FromRun(1, running.EndTurn("yielded"))).After(running).State);
        }
        if (words.Contains("limited") && happened == "take withdrawn" && !words.Contains("moving")) Assert.Null(after!.TakenQuestion);
        if (words.Contains("taking") && happened == "died" && !words.Contains("lost-question"))
            Assert.Contains(new Do.Open(), Machine.On(after, null, new Input.Admission(after!.Attempt, true)).Then);
        if (happened == "helper started")
            Assert.Equal(session!.Limits.OnLimit, Assert.Single(step.Written.OfType<SessionFact.Requested>()).OnLimit);
        if (happened == "limited" && words.Contains("summary")) Assert.Equal([4], after!.Waiting);
        if (words.Contains("taking") && next is "Stopped" or "WaitingOnPerson")
            Assert.Equal(words.Contains("waiting") ? [2] : Array.Empty<int>(), after!.Waiting);
        if (take == WorkTake.Direct && happened == "turn ended") Assert.Empty(Assert.Single(step.Then.OfType<Do.Reply>()).Body);
        if (words.Contains("helper") && happened == "turn ended" && next == "Done") Assert.Equal(words.Contains("said") ? "reviewed" : "", after!.Result);
        if (state is "Working" or "Working holding-interrupt" && happened is "limited" or "providerFailed" or "overflow" or "interrupted")
            Assert.Equal(after, step.Parking(session!));
        if (next == "Failed" && happened is "limited" or "providerFailed" or "overflow")
            Assert.Equal(happened, Assert.Single(step.Written.OfType<SessionFact.Closed>()).Failed);
        var actual = $"{string.Join(' ', step.Written.Select(Word))} / {string.Join(' ', step.Then.Select(Word))}".Trim();
        Assert.True((next, written) == (after?.State.ToString() ?? "none", actual), $"{state} + {happened} => {after?.State} | {actual}");
        if (after is not null) Assert.Equal(Enumerable.Range(1, after.Entries.Count), after.Entries.Select(e => e.N));
    }

    [Theory]
    [InlineData("unknown", 15)]
    [InlineData("unknown unknown", 30)]
    [InlineData("unknown unknown unknown", 60)]
    [InlineData("unknown unknown unknown unknown", 120)]
    [InlineData("unknown unknown unknown unknown unknown", 240)]
    [InlineData("unknown unknown unknown unknown unknown unknown", 240)]
    [InlineData("known unknown", 15)]
    [InlineData("unknown manual", 15)]
    [InlineData("unknown unknown manual", 30)]
    [InlineData("known known", 15)]
    [InlineData("unknown known", 30)]
    [InlineData("known later", 60)]
    public void The_limit_delay_counts_failed_probes(string limits, int minutes)
    {
        var s = new Session("s") { State = Working, Resident = true, Run = 1, Turn = 1, Turning = true };
        var now = DateTimeOffset.UnixEpoch;
        var reports = limits.Split(' ');
        foreach (var report in reports)
        {
            if (s.Limits.Wait is { } wait)
            {
                var manual = report == "manual";
                if (!manual) now = wait.Next;
                var entry = new Entry(s.Entries.Count + 1, manual ? Entry.Message : Entry.Reset, "continue");
                s = Session.Fold(s, new SessionFact.Entered("s", entry));
                s = Session.Fold(s, new SessionFact.TurnStarted("s", s.Run, s.Turn + 1, entry.N)) with { State = Working };
            }
            if (report is "known" or "later")
            {
                var reset = report == "known" ? now.AddSeconds(1) : now.AddHours(1).AddSeconds(-5);
                s = Session.Fold(s, new SessionFact.Limited("s", s.Run, null, reset));
            }
            s = Machine.On(s, null, new Input.FromRun(s.Run, s.EndTurn("limited") with { LimitedAt = now })).After(s);
        }
        var probe = reports[^1] is "unknown" or "manual";
        Assert.Equal((reports.Length, probe, now.AddMinutes(minutes)), (s.Limits.Wait!.Attempt, s.Limits.Wait.Probe, s.Limits.Wait.Next));
        Assert.Equal(s.Limits.Current!.Resets, s.Limits.Wait.Until);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_terminal_step_closes_a_registered_opening_before_the_session(bool handBack)
    {
        var opening = Rig.Fold(new Session("s") { State = Starting, Run = 1 }, Intent,
            new SessionFact.RunOpening("s", 2, 1, "launch"));
        Input input = handBack
            ? new Input.Published(Intent.Act, new(7, new Stored(8, 1, default, new Message(RuntimeService.Done, "s")), null, null, null))
            : new Input.Failed("open failed");
        var asked = Machine.On(opening, null, input);
        Assert.DoesNotContain(asked.Written, f => f is SessionFact.Closed or SessionFact.RunClosed);
        var step = Machine.On(asked.After(opening), null, new Input.Settled(2, Assert.Single(asked.Then.OfType<Do.Close>())));
        Assert.Equal(handBack ? Done : Failed, step.After(asked.After(opening)).State);
        var close = Assert.Single(step.Written.OfType<SessionFact.RunClosed>());
        Assert.Equal(2, close.Run);
        Assert.True(step.Written.IndexOf(close) < step.Written.IndexOf(Assert.Single(step.Written.OfType<SessionFact.Closed>())));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Entry.Message)]
    [InlineData(Entry.Reset)]
    public void Withdrawing_a_parked_question_ends_an_unspent_wait_but_keeps_an_accepted_wake(string? wake)
    {
        var s = new Session("s") { State = WaitingOnPerson, Resident = true, Run = 1 };
        s = Machine.On(s, null, new Input.Offer("check"), take: WorkTake.Direct).After(s);
        s = Machine.On(s, null, new Input.FromRun(1, s.EndTurn("limited")), take: WorkTake.Direct).After(s);
        s = Session.Fold(s, new SessionFact.RunClosed("s", 1, "parked", RunCause.Runtime));
        var reset = new Input.Reset(1, 1, "continue");
        if (wake is not null)
        {
            s = Machine.On(s, null, wake == Entry.Reset ? reset : new Verb.Say("now"), attached: true, take: WorkTake.Direct).After(s);
            if (wake == Entry.Message) s = Machine.On(s, null, new Input.Wake(), take: WorkTake.Direct).After(s);
            Assert.Equal(Starting, s.State);
        }
        var lost = Machine.On(s, null, new Input.Withdrawn(), take: WorkTake.Lost);
        s = lost.After(s);
        Assert.Null(s.TakenQuestion);
        if (wake is null) Assert.Null(s.Limits.Wait);
        else
        {
            Assert.Contains(new Do.Notify(), lost.Then);
            Assert.Equal(wake, s.NextInput?.Kind);
            Assert.Contains(new Do.Admit(), Machine.On(s, null, new Input.Wake()).Then);
        }
        Assert.Empty(Machine.On(s, null, reset).Written);
    }

    [Theory]
    [InlineData(WorkTake.None, false)]
    [InlineData(WorkTake.Direct, false)]
    [InlineData(WorkTake.Direct, true)]
    public void A_reset_precedes_the_deferred_answer_and_stop_during_admission_drops_only_the_reset(WorkTake take, bool moving)
    {
        var s = new Session("s") { State = Working, Resident = true, Turning = true, Run = 1, Turn = 1 };
        if (take == WorkTake.Direct)
        {
            s = Session.Fold(s, new SessionFact.Entered("s", new(1, Entry.Question, "check")));
            s = Session.Fold(s, new SessionFact.TurnStarted("s", 1, 1, 1));
        }
        s = Machine.On(s, null, new Input.FromRun(1, s.EndTurn("limited")), take: take).After(s);
        if (moving) s = Session.Fold(s, s.Limits.Wait! with { OnReset = new("s", new("p"), new("q"), LimitStep.Agent, false, []) });
        s = Session.Fold(s, new SessionFact.Entered("s", new(s.Entries.Count + 1, Entry.Answer, "reply")));
        s = Session.Fold(s, new SessionFact.RunClosed("s", 1, "parked", RunCause.Runtime));
        s = Machine.On(s, null, new Input.Reset(1, 1, "continue"), take: take).After(s);
        Assert.Equal(Entry.Reset, s.NextInput?.Kind);
        Assert.Equal(s.TakenQuestion, Session.Fold(s, new SessionFact.TurnStarted("s", 2, 2, s.NextInput!.N)).TakenQuestion);
        s = Machine.On(s, null, new Verb.Stop(), take: take).After(s);
        Assert.Equal(Entry.Answer, s.Entries[Assert.Single(s.Waiting) - 1].Kind);
    }

    [Fact]
    public void Losing_the_work_reply_retries_the_stop_without_the_take()
    {
        var s = new Session("s") { State = Queued };
        var stop = new Verb.Stop();
        Assert.Contains(Machine.On(s, stop, stop, take: WorkTake.Direct).Then, a => a is Do.Reply);
        Assert.Null(Machine.Retry(stop, lostWork: false));
        var retry = Assert.IsType<Verb.Stop>(Machine.Retry(stop, lostWork: true));
        Assert.Contains(new Do.Answer(), Machine.On(s, stop, retry).Then);
        var change = new Verb.ChangeLimit([LimitStep.Stop]);
        Assert.Same(change, Machine.Retry(change, lostWork: true));
    }

    [Theory]
    [InlineData("interrupted")]
    [InlineData("yielded")]
    public void A_persons_interrupt_holds_a_helper_through_direct_work_until_the_next_message(string reason)
    {
        var s = new Session("s") { Parent = new("parent", Intent.Act), State = Working, Turning = true, Resident = true, Run = 1, Turn = 1 };
        void Apply(Machine.Step step) => s = step.Written.Aggregate(s, (at, fact) => Session.Fold(at, fact));
        Input.FromRun End(string why) => new(1, new SessionFact.TurnEnded("s", 1, s.Turn, null, why));
        Apply(Machine.On(s, new Verb.Interrupt(), End("interrupted")));
        Apply(Machine.On(s, null, new Input.Offer("check"), take: WorkTake.Direct));
        var withdrawn = reason == "interrupted";
        if (withdrawn) Apply(Machine.On(s, null, new Input.Withdrawn(), take: WorkTake.Lost));
        var end = Machine.On(s, null, End(reason), take: withdrawn ? WorkTake.None : WorkTake.Direct);
        Apply(end);
        Assert.Equal(WaitingOnPerson, s.State);
        Apply(Machine.On(s, null, new Verb.Say("finish")));
        Apply(Machine.On(s, null, new Input.Wake()));
        Apply(ThroughClose(s, null, End("yielded")));
        Assert.Equal(Done, s.State);
    }

    [Fact]
    public void Helpers_return_once_each_in_outcome_order()
    {
        var children = new[] { "first", "second" }.Select(id => new Input.Returned(new(1, 1, id), new(id, id), 1)).ToArray();
        var parent = new Session("s")
        {
            State = Working, Turning = true, Open = children.ToImmutableDictionary(c => c.Act,
                c => new OpenAct(6, Intent with { Act = c.Act, Door = Session.HelperStart }, c.Close.Session)),
        };
        foreach (var result in new[] { children[1], children[0], children[1] })
            foreach (var fact in Machine.On(parent, null, result).Written) parent = Session.Fold(parent, fact);
        Assert.Equal(["second", "first"], parent.Waiting.Select(n => parent.Entries[n - 1].Act!.Id));
    }

    /// <summary>A fact's kind, with the turn a message went to mid-turn, the input a turn started from and how an act ended.</summary>
    static string Word(SessionFact fact) => fact.Kind[..fact.Kind.IndexOf('@')] + fact switch
    {
        SessionFact.Entered { Turn: { } turn } => $">{turn}",
        SessionFact.Entered { Entry.Kind: Entry.Partial } e => $":partial={e.Entry.Text}",
        SessionFact.TurnStarted t => $":{t.Input}",
        SessionFact.ActEnded o => $":{o.End.ToString().ToLowerInvariant()}",
        _ => "",
    };

    /// <summary>An action's name, with the attempt prepared, the input a turn starts from, the turn a message or an interrupt names, whether an act is allowed,
    /// and why a verb is refused.</summary>
    static string Word(Do action) => action switch
    {
        Do.Prepare p => $"prepare:{p.Attempt}",
        Do.GiveBack { Pause: true } => "giveback pause",
        Do.ReturnOffer { Wake: not null } => "returnoffer pause",
        Do.Release { Drain: true } => "drain release",
        Do.Reply r => $"reply:{r.Kind}",
        Do.Backoff b => $"backoff:{b.Attempt},{b.Run}",
        Do.Turn t => $"turn:{t.Input.N}",
        Do.Say s => $"say:{s.Running}",
        Do.Interrupt i => $"interrupt:{i.Running}",
        Do.Decide d => $"decide:{(d.Allow ? "allow" : "refuse")}",
        Do.Refuse r => $"refuse: {r.Why}",
        _ => action.GetType().Name.ToLowerInvariant(),
    };
}
