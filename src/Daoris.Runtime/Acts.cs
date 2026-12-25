using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    /// <summary>The note where the act still waited to be let begin (note 104).</summary>
    public const string UnstartedNote = "this act was cut off before it was let begin; nothing of it happened";

    static Step Completed(Session at, Verb? held, Report.ActDone d) => at.Open.GetValueOrDefault(d.Act) is { Intent.Door: null }
            ? Settled(at, held, Outcome(at, d.Act, d.Failed ? ActEnd.Failed : ActEnd.Done, d.Result, d.Tokens) with { About = d.About }, [])
            : Fail(at, held, $"the driver broke its card by reporting ActDone for {d.Act.Id} in run {d.Act.Run}, turn {d.Act.Turn}, with no such act of its own open");

    /// <summary>One the provider still holds is refused and the turn goes on. One that went ahead is recorded, and the session fails saying so: a program
    /// that acts beyond its role once cannot be trusted with the next act.</summary>
    static Step Barred(Session s, Verb? held, Input.Barred barred)
    {
        var (intent, why) = barred;
        if (!s.Receives(intent.Act)) return Then(s, held, intent);
        var after = Session.Fold(s, intent);
        return intent.Caught == Catch.Decided
            ? new([intent, Outcome(after, intent.Act, ActEnd.Refused, why)], [new Do.Decide(intent.Act, false, why)])
            : Fail(after, held, why, [intent]);
    }

    // Nothing began, so nothing is open or cut off. The agent's next window still shows what it tried.
    static Step TurnedAway(Session s, Verb? held, Input.TurnedAway away) => !s.InTurn(away.Intent.Act) ? Nothing
        : new([away.Intent, Outcome(Session.Fold(s, away.Intent), away.Intent.Act, ActEnd.Refused, away.Why, away.Tokens)], []);

    static Step Published(Session s, Verb? held, Input.Published publication, WindowBudget? budget)
    {
        var (act, answer, recovery) = publication;
        if (!s.Open.TryGetValue(act, out var open)) return Nothing;
        if (open.Intent.Door is null)
        {
            if (s.Inactive || answer.Word == Kinds.Ended) return Nothing;
            if (Allowed(answer)) return new([], [new Do.Decide(act, true, null)]);
            var why = Why(answer);
            return Settled(s, held, Outcome(s, act, ActEnd.Refused, why), [new Do.Decide(act, false, why)]);
        }
        if (Told(answer, recovery) is not { } end)
        {
            var cut = Cut(s, act, why: answer.Reply?.Message.Text);
            return Settled(s, held, cut, s.Receives(act) ? [new Do.Result(act, ActEnd.Failed, cut.Note.Text)] : [], recovery);
        }
        var text = answer.Reply?.Message.Text ?? Why(answer);
        // A tool receipt tells the agent which result will come back in a later turn.
        var asked = end == ActEnd.Done && open.Intent.Door == Session.Ask;
        var along = asked ? Handing.Read(answer.Reply?.Message) : null;
        // A question's files are read above, and what a hand-back gives goes to whoever asked for it.
        var made = !asked && open.Intent.Door != Session.HandBack && end != ActEnd.Refused && KeptFile.Of(answer.Reply!.Message) is { Count: > 0 } given ? given : null;
        var receipt = (end, open.Intent.Door) switch
        {
            (ActEnd.Done, Session.Ask) => Question.Receipt(text, along, RuntimeProtocol.SessionPrefix + s.Id),
            (ActEnd.Done, Session.HelperStart) => $"Helper {text} requested. Its result or failure will start a turn here automatically. "
                + "End this turn when you need it. Calling hand_back before it returns ends the helper.",
            (ActEnd.Done, Session.HandBack) when s.HasFollowUp || s.OpenOffers.Any() =>
                "Result saved. Input is pending. End this turn. Any outstanding input will come in a new turn here.",
            (ActEnd.Done, Session.HandBack) => text + " End the turn to finish or receive outstanding input.",
            _ => made is null ? text : Window.Text(new(0, Entry.ActResult, text) { Files = made }),
        };
        Do[] then = s.Receives(act) ? [new Do.Result(act, end, receipt) { Files = made }] : [];
        if (end == ActEnd.Done && open.Intent.Door == Session.HelperStart)
        {
            if (s.Inactive) return Settled(s, held, Outcome(s, act, ActEnd.Refused, "the parent has stopped or ended"), [], recovery);
            var helper = Helper.Read(open.Intent.Input);
            var start = new SessionFact.Requested(text, s.Role, s.Place, s.Folder, helper.Brief, helper.Cast, new(s.Id, act), s.Limits.OnLimit)
                { Lessons = s.Lessons };
            return Settled(s, held, start, then, recovery);
        }
        if (asked && Colleague.Read(answer.Reply!.Message) is { } colleague)
        {
            if (s.Inactive) return Settled(s, held, Outcome(s, act, ActEnd.Refused, "the asker has stopped or ended"), [], recovery);
            var (words, enclosed) = Handing.Told(Question.Read(open.Intent.Input).Text, along);
            var start = new SessionFact.Requested(text, colleague.Role, colleague.Place, s.Folder, words, null, new(s.Id, act))
                { Colleague = true, Lessons = colleague.Lessons, Companion = colleague.Companion, Origin = colleague.From, Files = enclosed };
            var step = Settled(s, held, start, then, recovery);
            return publication.Past?.Open(step, text, words, RuntimeProtocol.SessionPrefix + s.Id, null, enclosed) ?? step;
        }
        long? question = asked ? answer.Seq : null;
        var files = end == ActEnd.Done && open.Intent.Door == Session.HandBack && answer.Reply!.Message.Body is { Length: > 0 } kept
            ? JsonSerializer.Deserialize<IReadOnlyList<KeptFile>>(kept, SessionFact.Wire) : null;
        var outcome = Outcome(s, act, end, text, question: question) with { Files = files, With = along };
        return Settled(s, held, made is null ? outcome : outcome with { Result = outcome.Result with { Files = made } }, then, recovery, budget);
    }

    /// <summary>What an answer proves of a door's act, none where it may have taken effect. The kernel refuses or times out only what nobody took.
    /// A request that was withdrawn or lost its taker may have been at work. Asking again after a restart can itself be refused, without a
    /// request of its own, and that says nothing of what the first one came to.</summary>
    static ActEnd? Told(Answer answer, bool recovery) => answer.Reply?.Message.Kind switch
    {
        RuntimeProtocol.Done => ActEnd.Done,
        RuntimeProtocol.ActFailed => ActEnd.Failed,
        RuntimeProtocol.ActUnknown => null,
        null when answer.Word is Kinds.Ended or Kinds.Interrupted || recovery && answer.Seq == 0 => null,
        _ => ActEnd.Refused,
    };

    internal static bool Allowed(Answer answer) => answer.Word is null or Kinds.Released;
    internal static string Why(Answer answer) => answer.Reason is null ? answer.Word ?? "" : $"{answer.Word}: {answer.Reason}";

    static SessionFact.ActEnded Outcome(Session s, ActId act, ActEnd end, string text, int? tokens = null, long? question = null) =>
        new(s.Id, act, end, Next(s, Entry.ActResult, text) with { Act = act, Tokens = tokens }, question);

    static Step Settled(Session s, Verb? held, SessionFact fact, Do[] then, bool recovery = false, WindowBudget? budget = null)
    {
        var after = Session.Fold(s, fact);
        // A reader has no more work once its verdict is in. End the turn in the
        // hand-back commit, even if the provider never yields after the reply.
        if (s.Reader is { HandedBack: false } && after.Reader is { HandedBack: true } && fact is SessionFact.ActEnded handBack)
        {
            fact = handBack with { HandedBack = true };
            if (after.Turning)
            {
                var end = MarkInterrupt(after.EndTurn("yielded"), held, withdrawn: false);
                return new([fact, .. TurnEnd(after, end)], [.. then, new Do.Close()]);
            }
        }
        if (!after.Turning && s.Result is null && HandBack(after) is { } close)
            return HandedBack(after, held, [fact], close, budget);
        if (recovery && after.State is Starting or Queued && !after.Busy) then = [.. then, new Do.Admit()];
        if (fact is SessionFact.ActEnded { Question: { } id } && !after.Inactive) then = [.. then, new Do.Ask(id)];
        if (after.State == WaitingOnPerson && after.HasNext && !HandingBack(after))
        {
            if (!after.Resident) return Write(s, [fact], Starting, [.. then, new Do.Admit()]);
            if (HandingBack(s)) then = [.. then, new Do.Notify()];
        }
        if (after.CanRelease || !after.Resident && after.Open.IsEmpty && after.Inactive)
            then = [.. then, .. Release(after, held)];
        return Write(s, [fact], Acted(after), then);
    }

    /// <summary>The state an act's intent or outcome leaves: working, an act open, is acting, and acting, none open, working; any other state stays.</summary>
    static SessionState Acted(Session after) => after.State switch
    {
        Working when after.Busy => Acting,
        Acting when !after.Busy => Working,
        var same => same,
    };

    static SessionFact.CutOff Cut(Session s, ActId act, int offset = 0, string? why = null) =>
        new(s.Id, act, Next(s, Entry.CutOff, why is null ? SessionFact.CutOff.Unknown : $"{SessionFact.CutOff.Unknown}\n{why}", offset));

    /// <summary>The same cut-off for an act that is known never to have begun.</summary>
    internal static SessionFact.CutOff Unstarted(SessionFact.CutOff cut) =>
        cut with { Unstarted = true, Note = cut.Note with { Text = UnstartedNote } };

    static IEnumerable<SessionFact.CutOff> Cuts(Session s, SessionFact.TurnEnded? turn = null) =>
        s.Open.Values.Where(a => a.Intent.Door is null).OrderBy(a => a.Seq).Select(a => a.Intent.Act)
            .Where(act => turn is null || (act.Run, act.Turn) == (turn.Run, turn.Turn))
            .Select((act, offset) => Cut(s, act, offset));

    static bool DoorOpen(Session s) => s.Open.Values.Any(i => i.Intent.Door is not null);

    static bool HandingBack(Session s) => s.Open.Values.Any(i => i.Intent.Door == Session.HandBack);
}
