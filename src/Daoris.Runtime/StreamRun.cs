using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>One Hal tree speaking lines. Calls, incoming lines, readiness and opening cancellation
/// share a lock. The driver owns the protocol and supplies the interrupt for a still active turn.</summary>
public abstract partial class StreamRun(IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock) : IRun
{
    readonly ProgramStreams streams = program.Streams ?? throw new InvalidOperationException("the program has no streams");
    readonly Lock gate = new();
    readonly TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<Report> early = [];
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

    public static async Task<IRun> StartAsync(IMachine machine, TimeProvider clock, string name, IReadOnlyList<string> args,
        string folder, IReadOnlyDictionary<string, string> env, Func<ProgramStarted, StreamRun> create, CancellationToken ct)
    {
        var program = Value(await machine.StartAsync(name, args, folder, env, ct).ConfigureAwait(false));
        StreamRun run;
        try
        {
            run = create(program);
            run.Initialize();
        }
        catch
        {
            try
            {
                await Bounded(clock, token => machine.KillAsync(program.Tree, token)).ConfigureAwait(false);
                await Bounded(clock, token => machine.EndedAsync(program.Tree, token)).ConfigureAwait(false);
            }
            finally { program.Streams?.Dispose(); }
            throw;
        }
        return await run.Open(ct).ConfigureAwait(false);
    }

    async Task<IRun> Open(CancellationToken ct)
    {
        using var cancellation = ct.Register(() => AbortOpening(true));
        using var deadline = clock.CreateTimer(_ => AbortOpening(false), null, TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan);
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
            Close(cancel ? "cancelled" : "initialize timed out");
        }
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

    protected void Lost(string reason, bool warm)
    {
        refused = !Closing && !ready && warm;
        Close(reason);
    }

    protected Task Call(CancellationToken ct, Action call)
    {
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (!Closing && writeFailure is null) call();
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
