namespace Daoris.Runtime;

/// <summary>A driver can report Ready from inside Open. Hold the reports in order until the life can call
/// the run. An opening cancelled before hand-over still owns any run the driver returns.</summary>
sealed class RunOpening(SessionFact.RunOpened opened, Action<object> send) : IRunSink
{
    readonly Lock gate = new();
    readonly Queue<Report> early = [];

    public SessionFact.RunOpened Opened { get; private set; } = opened;
    public IRun? Run { get; private set; }

    public async Task StartAsync(RunPlan.Seed seed, IDriver driver, IMachine machine, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var run = await StartOrReseedAsync(seed, driver, machine, ct).ConfigureAwait(false);
            Complete(run, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception error) { Complete(null, error); }
    }

    void Complete(IRun? run, Exception? error)
    {
        lock (gate)
        {
            Run = run;
            while (early.TryDequeue(out var report)) send(report);
            if (error is not null) send(error);
        }
    }

    async Task<IRun> StartOrReseedAsync(RunPlan.Seed seed, IDriver driver, IMachine machine, CancellationToken ct)
    {
        try
        {
            return await driver.Open(seed.Start, this, machine, ct).ConfigureAwait(false);
        }
        catch (MarkRefusedException) when (seed.Start.Mark is not null)
        {
            ct.ThrowIfCancellationRequested();
            var retry = seed.Refused();
            Opened = retry.Opened;
            return await driver.Open(retry.Start, this, machine, ct).ConfigureAwait(false);
        }
    }

    public void Report(Report report)
    {
        lock (gate)
        {
            if (Run is null) early.Enqueue(report);
            else send(report);
        }
    }
}
