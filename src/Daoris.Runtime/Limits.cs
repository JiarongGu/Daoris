using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    static bool Waits(ImmutableArray<LimitStep> steps) => steps.IsDefault ||
        steps.FirstOrDefault(step => step is LimitStep.Wait or LimitStep.Stop) == LimitStep.Wait;

    static Step AtLimit(Session s, SessionFact[] facts, Do[] then, MovePlan.Decision? choice, ImmutableArray<LimitStep> steps)
    {
        if (choice?.Move is { } move) return Move(s, move, facts, then);
        if (!Waits(s.Limits.OnLimit ?? steps))
        {
            if (s.Parent is not null) return LimitedHelper(s, facts, then);
            Do[] close = s.Resident ? [new Do.Close(DropReports: false)] : [new Do.Close(), .. Release(s)];
            return Write(s, facts, Stopped, [.. then, .. close]);
        }
        var wait = choice?.Earlier ?? s.Limits.Reset.Waiting(s.Id);
        if (!s.Resident) then = [.. then, new Do.Close(), new Do.Leave()];
        if (Session.Fold(s, wait).NextInput is not null) then = [.. then, new Do.Notify()];
        return Write(s, [.. facts, wait], WaitingOnPerson, then);
    }

    static Step ChangeLimit(Session s, Verb.ChangeLimit change, MovePlan.Decision? choice)
    {
        if (s.Limits.Wait is null || !s.Listening) return Refused("it is not waiting at a limit");
        var step = choice?.Move is { } move ? Move(s, move, [], [new Do.Answer()])
            : Waits(change.Steps) ? new Step([choice?.Earlier ?? s.Limits.Reset.Waiting(s.Id)], [new Do.Answer()])
            : s.Parent is not null ? LimitedHelper(s, [], [new Do.Answer()])
            : Asked(s, new Verb.Stop(), false, true);
        return step.VerbAnswer is Do.Refuse ? step : step with { Written = step.Written.Insert(0, new SessionFact.LimitChanged(s.Id, change.Steps)) };
    }

    static Step LimitedHelper(Session s, SessionFact[] facts, Do[] then)
    {
        var failure = Fail(s, null, "limited", before: facts);
        return failure with { Then = [.. then, .. failure.Then] };
    }

    static Step Move(Session s, SessionFact.Moved move, SessionFact[] facts, Do[] then, bool reset = false)
    {
        var input = reset ? new SessionFact.Entered(s.Id, Next(s, Entry.Reset, "continue")) : Continue(s);
        Do next = s.Resident ? new Do.Close(DropReports: false) : Prepare(Session.Fold(s, move));
        return Write(s, [.. facts, move, input], Starting, [.. then, next]);
    }
}

public sealed partial class RuntimeService
{
    async Task<(Given? Choice, string? Error)> ExplainAsync(Session s, Cast cast, IEnumerable<string>? except, CancellationToken ct, bool automatic = false)
    {
        var answer = await Configured(ConfigurationService.Explain, s.Id, s.Attempt, s.Role, s.Place, ct, cast, except, automatic: automatic).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: ConfigurationService.Explained } reply) return (Given.FromBody(reply.Body), null);
        return (null, answer.Reply?.Message.Text ?? Machine.Why(answer));
    }

    async Task<MovePlan.Decision> ChooseAsync(Session s, Life life, ImmutableArray<LimitStep> steps, DateTimeOffset now)
    {
        var plan = MovePlan.Choose(s, s.Runs[^1].Cast, s.Limits.Reset, steps, life.Given!, Accounts, now, policy.Reserve,
            cast => Provider(cast).Item2);
        while (plan is MovePlan.Explain check)
        {
            var (choice, _) = await ExplainAsync(s, check.Cast, check.Except, life.Token).ConfigureAwait(false);
            life.Token.ThrowIfCancellationRequested();
            plan = check.Answer(choice);
        }
        return (MovePlan.Decision)plan;
    }

    static Input.Reset? ReadReset(string body)
    {
        try { return JsonSerializer.Deserialize<Input.Reset>(body, SessionFact.Wire); }
        catch (JsonException) { return null; }
    }

    static readonly Dictionary<string, LimitStep> Steps = Enum.GetValues<LimitStep>().ToDictionary(s => JsonNamingPolicy.CamelCase.ConvertName(s.ToString()));

    internal static ImmutableArray<LimitStep>? ReadSteps(Message m) =>
        m.Attrs["onLimit"] is Value.Texts { V.IsEmpty: false } list && list.V.All(Steps.ContainsKey)
            ? list.V.Select(name => Steps[name]).ToImmutableArray() : null;

    Task WithPolicyAsync(Read read)
    {
        var m = read.Message.Message;
        var start = m.Kind == Start;
        if (start && m.Attrs["onLimit"] is null) return StartAsync(read, null);
        if (ReadSteps(m) is not { } steps)
            return handle.Acknowledge(read.Receipt, Refusal(m, "onLimit needs a nonempty list of limit steps"));
        return start ? StartAsync(read, steps) : AskAsync(read, new Verb.ChangeLimit(steps));
    }
}
