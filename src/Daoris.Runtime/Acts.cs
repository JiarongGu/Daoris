using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    /// <summary>The note a cut-off act leaves (note 41).</summary>
    public const string CutOffNote = "this act was cut off; its effect is unknown; look before doing it again";

    static Step Completed(Session at, Verb? held, Report.ActDone d) => at.Open.GetValueOrDefault(d.Act) is { Intent.Door: null }
            ? Settled(at, held, Outcome(at, d.Act, ActEnd.Done, d.Result, d.Tokens), [])
            : Fail(at, held, $"the driver broke its card by reporting ActDone for {d.Act.Id} in run {d.Act.Run}, turn {d.Act.Turn}, with no such act of its own open");

    static Step Published(Session s, Verb? held, Input.Published publication)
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
        if (answer.Word == Kinds.Ended && open.Intent.Door.StartsWith("plugin.", StringComparison.Ordinal))
            return Settled(s, held, Outcome(s, act, ActEnd.Cancelled, "Plugin call cancelled."), [], recovery);
        var end = answer.Reply?.Message.Kind == RuntimeProtocol.Done ? ActEnd.Done : ActEnd.Refused;
        var text = answer.Reply?.Message.Text ?? Why(answer);
        Do[] then = s.Receives(act) ? [new Do.Result(act, end, text)] : [];
        if (recovery && answer.Reply is null) return Settled(s, held, Cut(s, act), then, recovery);
        if (end == ActEnd.Done && open.Intent.Door == Session.HelperStart)
        {
            if (s.Inactive) return Settled(s, held, Outcome(s, act, ActEnd.Refused, "the parent has stopped or ended"), [], recovery);
            var helper = Helper.Read(open.Intent.Input);
            var start = new SessionFact.Requested(text, s.Role, s.Place, s.Folder, helper.Brief, helper.Cast, new(s.Id, act), s.Limits.OnLimit)
                { Lessons = s.Lessons };
            return Settled(s, held, start, then, recovery);
        }
        long? question = end == ActEnd.Done && open.Intent.Door == Session.Ask ? answer.Seq : null;
        return Settled(s, held, Outcome(s, act, end, text, question: question), then, recovery);
    }

    internal static bool Allowed(Answer answer) => answer.Word is null or Kinds.Released;
    internal static string Why(Answer answer) => answer.Reason is null ? answer.Word ?? "" : $"{answer.Word}: {answer.Reason}";

    static SessionFact.ActEnded Outcome(Session s, ActId act, ActEnd end, string text, int? tokens = null, long? question = null) =>
        new(s.Id, act, end, Next(s, Entry.ActResult, text) with { Act = act, Tokens = tokens }, question);

    static Step Settled(Session s, Verb? held, SessionFact fact, Do[] then, bool recovery = false)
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
            return HandedBack(after, held, [fact], close);
        if (recovery && after.State is Starting or Queued && !after.Busy) then = [.. then, new Do.Admit()];
        if (fact is SessionFact.ActEnded { Question: { } id } && !after.Inactive) then = [.. then, new Do.Ask(id)];
        if (after.State == WaitingOnPerson && after.NextInput is not null && !HandingBack(after))
        {
            if (!after.Resident) return Write(s, [fact], Starting, [.. then, new Do.Admit()]);
            if (HandingBack(s)) then = [.. then, new Do.Notify()];
        }
        if (!after.Resident && after.Open.IsEmpty && (after.Inactive || after.Listening && !after.NeedsConsumer))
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

    static SessionFact.CutOff Cut(Session s, ActId act, int offset = 0) => new(s.Id, act, Next(s, Entry.CutOff, CutOffNote, offset));

    static IEnumerable<SessionFact.CutOff> Cuts(Session s, SessionFact.TurnEnded? turn = null) =>
        s.Open.Values.Where(a => a.Intent.Door is null).OrderBy(a => a.Seq).Select(a => a.Intent.Act)
            .Where(act => turn is null || (act.Run, act.Turn) == (turn.Run, turn.Turn))
            .Select((act, offset) => Cut(s, act, offset));

    static bool DoorOpen(Session s) => s.Open.Values.Any(i => i.Intent.Door is not null);

    static bool HandingBack(Session s) => s.Open.Values.Any(i => i.Intent.Door == Session.HandBack);
}
