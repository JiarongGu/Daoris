using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A driver can report Ready from inside Open. Hold the reports in order until the life can call
/// the run. An opening cancelled before hand-over still owns any run the driver returns.</summary>
sealed class RunOpening(SessionFact.RunOpened opened, Action<object> send, RunMachine machine) : IRunSink
{
    readonly Lock gate = new();
    readonly Queue<Report> early = [];
    Action<object>? forward = send;

    public SessionFact.RunOpened Opened { get; } = opened;
    public IRun? Run { get; private set; }
    public Report.RunEnded? End { get; private set; }

    public void Detach()
    {
        lock (gate)
        {
            forward = null;
            early.Clear();
        }
    }

    public async Task StartAsync(RunPlan.Seed seed, IDriver driver, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var start = await machine.ForSiteAsync(seed.Start, ct).ConfigureAwait(false);
            var run = await driver.Open(start, this, machine, ct).ConfigureAwait(false);
            Complete(run, null);
        }
        catch (MarkRefusedException) when (seed.Start.Mark is not null)
        {
            machine.Seal();
            lock (gate) forward?.Invoke(seed.Refused());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested || machine.Sealed) { Complete(null, null); }
        catch (TimeoutException late) when (late is not RecordWrites.Expired)
        {
            Report(new Report.RunEnded(late.Message));
            Complete(null, null);
        }
        catch (Exception error)
        {
            machine.Seal();
            Complete(null, error);
        }
    }

    void Complete(IRun? run, Exception? error)
    {
        lock (gate)
        {
            Run = run;
            if (forward is null) return;
            while (early.TryDequeue(out var report)) forward(report);
            if (error is not null) forward(error);
        }
    }

    public void Report(Report report)
    {
        lock (gate)
        {
            if (forward is null || End is not null) return;
            if (report is Report.RunEnded end)
            {
                if (Run is null && !early.Any(r => r is Report.Ready)) report = end = machine.Unanswered(end);
                End = end;
                machine.Seal();
            }
            if (Run is null) early.Enqueue(report);
            else forward(report);
        }
    }
}
