using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public sealed record Limit(string? Account, string? Family, DateTimeOffset? Resets, int Attempts)
{
    internal static Limit From(Limit? previous, SessionFact.Limited? hit, string? account)
    {
        account = hit?.Account ?? account;
        var attempts = previous is not null && (previous.Account, previous.Family) == (account, hit?.Family) ? previous.Attempts : 0;
        return new(account, hit?.Family, hit?.Resets, attempts);
    }

    internal SessionFact.Waiting Wait(string id, DateTimeOffset now)
    {
        var due = Resets?.AddSeconds(5);
        if (due > now) return new(id, Account, Resets, false, Attempts, due.Value);
        return new(id, Account, null, true, Attempts, now.AddMinutes(15 << Math.Min(Attempts - 1, 4)));
    }
}

public static partial class Machine
{
    static SessionFact.Became LostQuestion(Session s) => new(s.Id, WaitingOnPerson, "question withdrawn");

    static bool Waits(ImmutableArray<LimitStep> steps) => steps.IsDefault ||
        steps.FirstOrDefault(step => step is LimitStep.Wait or LimitStep.Stop) == LimitStep.Wait;

    static Step AtLimit(Session s, SessionFact[] facts, Do[] then, Input.FromRun report)
    {
        if (!Waits(s.OnLimit ?? report.OnLimit))
            return Write(s, facts, Stopped, s.Resident ? [.. then, new Do.Close(DropReports: false)] : [.. then, new Do.Close(), .. Release(s)]);
        var wait = s.Limit!.Wait(s.Id, report.At);
        if (!s.Resident) then = [.. then, new Do.Close(), new Do.Leave()];
        if (Session.Fold(s, wait).NextInput is not null) then = [.. then, new Do.Notify()];
        return Write(s, [.. facts, wait], WaitingOnPerson, then);
    }

    static Step ChangeLimit(Session s, Verb.ChangeLimit change)
    {
        if (s.Wait is null || s.State != WaitingOnPerson) return Refused("it is not waiting at a limit");
        var step = Waits(change.Steps) ? new Step([], [new Do.Answer()]) : Asked(s, new Verb.Stop(), false, true);
        return step.VerbAnswer is Do.Refuse ? step : step with { Written = step.Written.Insert(0, new SessionFact.LimitChanged(s.Id, change.Steps)) };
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

    Task WithPolicyAsync(Read read)
    {
        var m = read.Message.Message;
        var start = m.Kind == Start;
        if (start && m.Attrs["onLimit"] is null) return StartAsync(read, null);
        if (m.Attrs["onLimit"] is not Value.Texts { V.IsEmpty: false } list || !list.V.All(Steps.ContainsKey))
            return handle.Acknowledge(read.Receipt, Refusal(m, "onLimit needs a nonempty list of limit steps"));
        var steps = list.V.Select(name => Steps[name]).ToImmutableArray();
        return start ? StartAsync(read, steps) : AskAsync(read, new Verb.ChangeLimit(steps));
    }
}
