using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The runtime's numbers (note 41), given when it opens; slice 1 reads one: how many runs may be resident at once, admission's stand-in (D27).
/// </summary>
public sealed record Policy(int Resident);

public sealed class RuntimeService
{
    public const string Requests = "runtime";
    public const string Start = "session.start@1", Started = "session.started@1", Refused = "runtime.refused@1";
    public const string Opened = "session.opened@1", Entered = "context.entry@1", RunOpened = "run.opened@1", TurnStarted = "turn.started@1",
        ActIntent = "act.intent@1", ActOutcome = "act.outcome@1", TurnEnded = "turn.ended@1", Closed = "session.closed@1", RunClosed = "run.closed@1";
    public const string HandBack = "act.hand_back@1", Done = "act.done@1";

    readonly Handle handle;

    RuntimeService(Handle handle) => this.handle = handle;

    public static async Task<RuntimeService> OpenAsync(Handle handle, Func<long, Handle> attach, IEnumerable<IDriver> drivers, Policy policy, TimeSpan lease,
        TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, [Start, HandBack], 1, lease).ConfigureAwait(false);
        return new RuntimeService(handle);
    }

    public async Task RunAsync()
    {
        while (await handle.ReadAsync().ConfigureAwait(false) is not null) { }
    }
}
