using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>One Hal tree speaking lines. Calls, incoming lines, readiness and opening cancellation
/// share a lock. The driver owns the protocol and supplies the interrupt for a still active turn.</summary>
public abstract partial class StreamRun(IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock, bool warm) : IRun
{
    readonly ProgramStreams streams = program.Streams ?? throw new InvalidOperationException("the program has no streams");
    readonly Lock gate = new();
    readonly TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<Report> early = [];
    static readonly TimeSpan OpeningTimeout = TimeSpan.FromMinutes(1);
    const string TimedOut = "opening timed out";

    long openingStarted;
    bool ready, cancelled, refused;

    protected string Tree => program.Tree;
    protected IMachine Machine => machine;
    protected CancellationToken Stopping { get; private set; }
    protected abstract void Initialize();
    protected abstract void Read(string? line, string loss);
    protected abstract void Interrupt(int? turn);
    protected abstract void Turn(int turn, Entry input);
    protected abstract void Say(int turn, Entry message);
    protected abstract void Decide(ActId act, bool allow, string? reason);
    protected abstract void Result(ActId act, ActEnd end, string text);
    protected virtual void Sending(string line) { }
    protected virtual void Received(string line, bool stdout) { }

    public static T Value<T>(CallResult<T> result) where T : class => result.Fault is { } fault
        ? throw new HalFault(fault, result.Reason) : result.Value ?? throw new InvalidOperationException("missing Hal reply");

    public sealed record Prepared(string Program, IReadOnlyList<string> Arguments, string Folder,
        IReadOnlyDictionary<string, string> Environment, Func<ProgramStarted, StreamRun> Create);

    public static async Task<IRun> StartAsync(IMachine machine, TimeProvider clock, Func<CancellationToken, Task<Prepared>> prepare,
        CancellationToken ct)
    {
        var since = clock.GetTimestamp();
        using var deadline = new CancellationTokenSource(OpeningTimeout, clock);
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        var token = opening.Token;
        Prepared plan;
        try { plan = await Task.Run(() => prepare(token), token).WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException(TimedOut);
        }
        // A late successful reply still owns streams. The life already owns the group.
        var launching = Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            if (clock.GetElapsedTime(since) >= OpeningTimeout) throw new TimeoutException(TimedOut);
            return await machine.StartAsync(plan.Program, plan.Arguments, plan.Folder, plan.Environment, token).ConfigureAwait(false);
        });
        ProgramStarted program;
        try { program = Value(await launching.WaitAsync(token).ConfigureAwait(false)); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _ = ReleaseLate();
            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException(TimedOut);
        }
        StreamRun run;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (clock.GetElapsedTime(since) >= OpeningTimeout) throw new TimeoutException(TimedOut);
            run = plan.Create(program);
            run.openingStarted = since;
            run.Initialize();
        }
        catch
        {
            await End(program).ConfigureAwait(false);
            throw;
        }
        return await run.Open(ct, deadline.Token).ConfigureAwait(false);

        async Task ReleaseLate()
        {
            await ((Task)launching).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (launching.IsCompletedSuccessfully && launching.Result.Value is { } late) await End(late).ConfigureAwait(false);
        }

        async Task End(ProgramStarted program)
        {
            try
            {
                await Bounded(clock, token => machine.KillAsync(program.Tree, token)).ConfigureAwait(false);
            }
            finally { program.Streams?.Dispose(); }
        }
    }

    async Task<IRun> Open(CancellationToken ct, CancellationToken deadline)
    {
        using var cancellation = ct.Register(() => AbortOpening(true));
        using var timeout = deadline.Register(() => AbortOpening(false));
        lifetime = Serve();
        var first = await Task.WhenAny(opened.Task, lifetime).ConfigureAwait(false);
        await first.ConfigureAwait(false);
        if (cancelled) throw new OperationCanceledException(ct);
        return this;
    }

    void AbortOpening(bool cancel)
    {
        lock (gate)
        {
            if (ready || Closing) return;
            cancelled = cancel;
            Close(cancel ? "cancelled" : TimedOut);
        }
    }

    // A due timer may still be waiting for the gate. Check its deadline before advancing the opening.
    bool Expired()
    {
        if (ready || clock.GetElapsedTime(openingStarted) < OpeningTimeout) return false;
        AbortOpening(false);
        return true;
    }

    protected void Publish(Report report)
    {
        if (report is Report.RunEnded end) Close(end.Reason);
        else if (report is Report.Ready)
        {
            ready = true;
            sink.Report(report);
            foreach (var held in early) sink.Report(held);
            early.Clear();
            opened.TrySetResult();
        }
        else if (ready) sink.Report(report);
        else early.Add(report);
    }

    protected void Lost(string reason)
    {
        refused = !Closing && !ready && warm;
        Close(reason);
    }

    protected Task Call(CancellationToken ct, Action call)
    {
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (!Closing && writeFailure is null && !Expired()) call();
        }
        return Task.CompletedTask;
    }

    Task IRun.Turn(int turn, Entry input, CancellationToken ct) => Call(ct, () => Turn(turn, input));
    Task IRun.Say(int turn, Entry message, CancellationToken ct) => Call(ct, () => Say(turn, message));
    Task IRun.Decide(ActId act, bool allow, string? reason, CancellationToken ct) => Call(ct, () => Decide(act, allow, reason));
    Task IRun.Result(ActId act, ActEnd end, string text, CancellationToken ct) => Call(ct, () => Result(act, end, text));
    Task IRun.Interrupt(int turn, CancellationToken ct) => Call(ct, () => Interrupt(turn));

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (!Closing && writeFailure is null)
            {
                Interrupt(null);
                Close("closed");
            }
        }
        return new(lifetime);
    }
}
