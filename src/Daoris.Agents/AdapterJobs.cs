using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Agents;

/// <summary>What an adapter's install or update stands at: running since `Began`, or (with `Failed`, in catalogue words) the last one that failed.</summary>
public sealed record AdapterJob(AgentId Kind, bool Update, DateTimeOffset Began, Words? Failed = null);

/// <summary>The installs and updates of the agents' adapters that the provider list presses: the toolchain's own update of one kind (the very one the console's `agent update` runs),
/// at most one for a kind at a time, each with its cancel. A sign-in never installs; this does, from the provider list, before anyone signs in.</summary>
public sealed class AdapterJobs(ToolchainUpdater updater, Toolchain toolchain, TimeProvider clock, Action<string>? log = null)
{
    readonly object gate = new();
    readonly Dictionary<string, (AdapterJob Job, Task Task, CancellationTokenSource Cancel)> running = [];
    readonly Dictionary<string, AdapterJob> failed = [];

    /// <summary>Raised when a job starts and when it ends, for the rows that show them.</summary>
    public event Action? Changed;

    /// <summary>The job running for a kind, else the last that failed (until the next starts); null for none.</summary>
    public AdapterJob? Of(AgentId kind)
    {
        lock (gate) return running.TryGetValue(kind.Value, out var run) ? run.Job : failed.GetValueOrDefault(kind.Value);
    }

    /// <summary>The version of the adapter installed for a kind; null where none is.</summary>
    public string? VersionOf(AgentId kind) => toolchain.Entry(kind)?.Version;

    /// <summary>Starts the install (or the update, when `update`) of a kind to its latest version, and returns the job's task, which never throws; one already running is that same task. A kind that ships as no package is refused.</summary>
    public Task Start(AgentId kind, bool update)
    {
        if (!AgentAdapter.Shipped.Any(a => a.Id == kind && a.Package is not null)) throw new ArgumentException($"'{kind.Value}' ships as no package, so there is nothing to install", nameof(kind));
        Task task;
        lock (gate)
        {
            if (running.TryGetValue(kind.Value, out var existing)) return existing.Task;
            var cancel = new CancellationTokenSource();
            var job = new AdapterJob(kind, update, clock.GetUtcNow());
            task = Task.Run(() => RunAsync(job, cancel));
            running[kind.Value] = (job, task, cancel);
            failed.Remove(kind.Value);
        }
        Changed?.Invoke();
        return task;
    }

    async Task RunAsync(AdapterJob job, CancellationTokenSource cancel)
    {
        Words? why = null;
        var took = System.Diagnostics.Stopwatch.StartNew();
        try { log?.Invoke($"{(job.Update ? "updating" : "installing")} {job.Kind.Value}: {await updater.UpdateAsync(job.Kind, null, cancel.Token)} ({took.Elapsed.TotalSeconds:0.0} s)"); }
        catch (OperationCanceledException) { log?.Invoke($"the {(job.Update ? "update" : "install")} of {job.Kind.Value} was cancelled"); }
        catch (Exception e)   // whatever it threw, its cause is the log's; the card says it did not finish
        {
            log?.Invoke($"the {(job.Update ? "update" : "install")} of {job.Kind.Value} failed: {e.Message}");
            why = new Words(AccountWords.AdapterFailed);
        }
        lock (gate)
        {
            running.Remove(job.Kind.Value);
            if (why is not null) failed[job.Kind.Value] = job with { Failed = why };
        }
        cancel.Dispose();
        Changed?.Invoke();
    }

    /// <summary>Stops the job of a kind and answers once it has ended: true when there was one to stop, false when none runs.</summary>
    public async Task<bool> CancelAsync(AgentId kind)
    {
        (AdapterJob Job, Task Task, CancellationTokenSource Cancel) run;
        lock (gate)
            if (!running.TryGetValue(kind.Value, out run)) return false;
        try { run.Cancel.Cancel(); }
        catch (ObjectDisposedException) { return false; }   // it ended as the cancel came
        await run.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return true;
    }
}
