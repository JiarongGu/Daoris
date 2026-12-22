using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>A run sink can also observe the actual stdin writes and line reads, including the drain at close.
/// Withhold runs before enqueueing. Release queues a held line without offering it to Withhold again.</summary>
public interface IStreamCapture
{
    Action<string> Close { set; }
    Action<string> Release { set; }
    bool Withhold(string line);
    void Sending(string line);
    void Received(string line, bool stdout);
}

/// <summary>One Hal tree speaking lines. Calls, incoming lines, readiness and opening cancellation
/// share a lock. The driver owns the protocol and supplies the interrupt for a still active turn.</summary>
public abstract partial class StreamRun(IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock, bool warm) : IRun
{
    readonly IStreamCapture? capture = sink as IStreamCapture;
    readonly ProgramStreams streams = program.Streams ?? throw new InvalidOperationException("the program has no streams");
    readonly Lock gate = new();
    readonly TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<Report> early = [];
    static readonly TimeSpan OpeningTimeout = TimeSpan.FromMinutes(1);
    const string TimedOut = "opening timed out";

    long openingStarted;
    bool ready, cancelled, refused, protocolFailure;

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

    public static T Value<T>(CallResult<T> result) where T : class => result.Fault is { } fault
        ? throw new HalFault(fault, result.Reason) : result.Value ?? throw new InvalidOperationException("missing Hal reply");

    public sealed record Prepared(string Program, IReadOnlyList<string> Arguments, string Folder,
        IReadOnlyDictionary<string, string> Environment, Func<ProgramStarted, StreamRun> Create);

    /// <summary>Every driver launches over the environment Hal requires, building its own on it (<see cref="ProgramEnvironment.Start"/>) so its
    /// variables are named as the system names them. Prepare receives it with the opening token.</summary>
    public static async Task<IRun> StartAsync(IMachine machine, TimeProvider clock,
        Func<ProgramEnvironment, CancellationToken, Task<Prepared>> prepare, CancellationToken ct)
    {
        var since = clock.GetTimestamp();
        using var deadline = new CancellationTokenSource(OpeningTimeout, clock);
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        var token = opening.Token;
        Prepared plan;
        try
        {
            plan = await Task.Run(async () => await prepare(Value(await machine.EnvironmentAsync(token).ConfigureAwait(false)), token)
                .ConfigureAwait(false), token).WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException(TimedOut);
        }
        // The caller can leave at its bound. The starter still releases any late streams.
        var started = new TaskCompletionSource<CallResult<ProgramStarted>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = token.Register(() => started.TrySetCanceled(token));
        _ = Task.Run(async () =>
        {
            CallResult<ProgramStarted> result;
            try
            {
                token.ThrowIfCancellationRequested();
                if (clock.GetElapsedTime(since) >= OpeningTimeout) throw new TimeoutException(TimedOut);
                result = await machine.StartAsync(plan.Program, plan.Arguments, plan.Folder, plan.Environment, token).ConfigureAwait(false);
            }
            catch (Exception e) { started.TrySetException(e); return; }
            if (token.IsCancellationRequested) started.TrySetCanceled(token);
            if (!started.TrySetResult(result) && result.Value is { } late) await End(late).ConfigureAwait(false);
        });
        ProgramStarted program;
        try { program = Value(await started.Task.ConfigureAwait(false)); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException(TimedOut);
        }
        StreamRun run;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (clock.GetElapsedTime(since) >= OpeningTimeout) throw new TimeoutException(TimedOut);
            run = plan.Create(program);
            run.openingStarted = since;
            run.capture?.Close = run.Close;
            run.capture?.Release = run.Enqueue;
            run.Initialize();
        }
        catch
        {
            await End(program).ConfigureAwait(false);
            throw;
        }
        return await run.Open(ct, deadline.Token).ConfigureAwait(false);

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
        if (report is Report.RunEnded end)
        {
            // A terminal codec error can race disposal. Keep it through the
            // drain even when the process handles stdin closing with exit 0.
            protocolFailure = true;
            Close(end.Reason);
        }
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
