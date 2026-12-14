using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public sealed record Limit(string? Provider, string? Account, string? Family, bool Summary, DateTimeOffset? Resets, int Attempts, int FailedProbes)
{
    internal (string? Provider, string? Account, string? Family) Scope => (Provider, Account, Family);

    internal static IEnumerable<LimitStep> Moves(ImmutableArray<LimitStep> steps) => steps.TakeWhile(step => step is LimitStep.Account or LimitStep.Agent);

    internal static Limit From(Limit? previous, SessionFact.Limited? hit, SessionFact.RunOpened? run)
    {
        var account = hit?.Account ?? run?.Cast.Account;
        if (previous is not null && previous.Scope != (run?.Provider, account, hit?.Family))
            previous = null;
        return new(run?.Provider, account, hit?.Family, run?.Summary is not null, hit?.Resets, previous?.Attempts ?? 0, previous?.FailedProbes ?? 0);
    }

    internal Limit End(bool probe) => this with
    {
        Attempts = Attempts + 1,
        FailedProbes = probe && Attempts > 0 ? FailedProbes + 1 : FailedProbes,
    };

    internal AccountUsage.Reset Wait(DateTimeOffset now)
    {
        var due = Resets?.AddSeconds(5);
        var backoff = now.AddMinutes(15 << Math.Min(FailedProbes, 4));
        if (due > now) return new(Resets, Attempts > 1 && due < backoff ? backoff : due.Value, this);
        return new(null, backoff, this);
    }
}

public static partial class Machine
{
    static bool Waits(ImmutableArray<LimitStep> steps) => steps.IsDefault ||
        steps.FirstOrDefault(step => step is LimitStep.Wait or LimitStep.Stop) == LimitStep.Wait;

    static Step AtLimit(Session s, SessionFact[] facts, Do[] then, Input.FromRun report)
    {
        if (report.Move is { } move) return Move(s, move, facts, then);
        if (!Waits(s.OnLimit ?? report.OnLimit))
        {
            if (s.Parent is not null) return LimitedHelper(s, facts, then);
            Do[] close = s.Resident ? [new Do.Close(DropReports: false)] : [new Do.Close(), .. Release(s)];
            return Write(s, facts, Stopped, [.. then, .. close]);
        }
        var wait = report.Earlier ?? s.Limit!.Wait(report.At).Waiting(s.Id);
        if (!s.Resident) then = [.. then, new Do.Close(), new Do.Leave()];
        if (Session.Fold(s, wait).NextInput is not null) then = [.. then, new Do.Notify()];
        return Write(s, [.. facts, wait], WaitingOnPerson, then);
    }

    static Step ChangeLimit(Session s, Verb.ChangeLimit change)
    {
        if (s.Wait is null || s.State != WaitingOnPerson) return Refused("it is not waiting at a limit");
        var step = change.Move is { } move ? Move(s, move, [], [new Do.Answer()])
            : Waits(change.Steps) ? new Step([change.Earlier ?? s.Limit!.Wait(s.LimitedAt).Waiting(s.Id)], [new Do.Answer()])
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
