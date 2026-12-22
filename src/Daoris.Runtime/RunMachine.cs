using System.Collections.Concurrent;
using Daoris.Admission;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The calls a driver makes through Hal as the session. A replay supplies the same calls without a process.</summary>
public interface IMachine
{
    Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct);

    /// <summary>Whole files directly in this folder matching the suffix. An absent folder is empty.
    /// A failed listing or a missing listed file fails the reading.</summary>
    Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct);

    /// <summary>Hal's required variables and the system's rule for their names, which a launch is built over.</summary>
    Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct);

    /// <summary>Start in a fresh group registered to this run. Closing bars further starts.</summary>
    Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct);

    /// <summary>The exit code Hal tells the starter for this tree.</summary>
    Task<int> EndedAsync(string tree, CancellationToken ct);

    Task<CallResult> StopAsync(string tree, CancellationToken ct);

    Task<CallResult> KillAsync(string tree, CancellationToken ct);
}

/// <summary>Each start has its own group. Its exit can arrive before the start reply or after
/// the session has changed machines. The route holds only that start's promise.</summary>
sealed class RunExits
{
    readonly ConcurrentDictionary<(long, string), Exit> pending = new();

    public sealed class Exit(Action remove) : TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        int readers;
        bool retired;

        public void Retire()
        {
            lock (this)
            {
                retired = true;
                if (readers != 0) return;
                remove();
                TrySetCanceled();
            }
        }

        public async Task<int> Read(CancellationToken ct)
        {
            lock (this) readers++;
            try { return await Task.WaitAsync(ct).ConfigureAwait(false); }
            finally { lock (this) if (--readers == 0 && retired) Retire(); }
        }
    }

    public Exit Expect(long owner, string launch) =>
        pending[(owner, launch)] = new(() => pending.TryRemove((owner, launch), out _));

    public void Forget(long owner, string launch) => pending.GetValueOrDefault((owner, launch))?.Retire();

    public void Ended(long owner, string tree, int code)
    {
        var slash = tree.LastIndexOf('/');
        if (slash > 0 && pending.TryRemove((owner, tree[..slash]), out var exit)) exit.TrySetResult(code);
    }
}

sealed class RunMachine(Handle agent, RunExits routes, CancellationToken detached, RecordWrites writes,
    Action<object> send, Func<string, Task<GroupUsage?>> end, IEqualityComparer<string> names, Func<string, string> folderName, Ticket? place = null) : IMachine
{
    readonly HalClient hal = new(agent);
    readonly ConcurrentDictionary<string, RunExits.Exit> exits = new();
    readonly CancellationTokenSource retired = new();
    readonly List<string> launches = [];
    long? opened;
    public RunUsage? Usage { get; private set; }

    // Only the life registers or settles launches. A cancelled waiter cannot
    // take its name back, even if it withdraws before Hal answers the start.
    public sealed class Registration(RunMachine scope) : TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        public bool Active(RunMachine current) => scope == current && !scope.retired.IsCancellationRequested;
    }

    public async Task RegisterAsync(Registration request, Session session, int run, Func<SessionFact.RunOpening, Task> commit)
    {
        if (!request.Active(this)) return;
        var name = $"launch-{Guid.NewGuid():N}";
        try { await commit(new(session.Id, run, session.Attempt, name)).ConfigureAwait(false); }
        catch (Exception error) { request.SetException(error); return; }
        launches.Add(name);
        request.SetResult(name);
    }

    // Seal and adding the live name must agree on which went first, even on abandonment.
    public void Seal() { lock (launches) retired.Cancel(); }
    public bool Sealed => retired.IsCancellationRequested;

    public async Task SettleAsync()
    {
        Seal();
        try
        {
            var groups = await Task.WhenAll(launches.Select(end)).ConfigureAwait(false);
            if (opened is { } first && groups.All(g => g is not null))
                Usage = new(groups.Sum(g => g!.MemoryPeak), TimeSpan.FromTicks(groups.Sum(g => g!.Processor.Ticks)),
                    writes.Clock.GetElapsedTime(first));
        }
        finally { foreach (var name in launches) routes.Forget(agent.Consumer, name); }
    }

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
        writes.RetryAsync(() => hal.StatAsync(folderName(path), writes.Deadline, cancel: ct), ct);

    public async Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct)
    {
        var opened = await writes.RetryAsync(() => hal.OpenLeaseAsync(folderName(folder), writes.Deadline, cancel: ct), ct).ConfigureAwait(false);
        using var held = StreamRun.Value(opened);
        return await ReadFromAsync(held, suffix, names, ct).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<byte[]>> ReadFromAsync(ILease held, string suffix, IEqualityComparer<string> names, CancellationToken ct)
    {
        // Keep the lease and the opening drain attached to an operation already in flight.
        ct.ThrowIfCancellationRequested();
        if (await held.StatAsync("").ConfigureAwait(false) is null) return [];
        ct.ThrowIfCancellationRequested();
        var files = new List<byte[]>();
        foreach (var (path, entry) in await held.ListAsync().ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            if (entry.Folder || path.Length < suffix.Length || !names.Equals(path[^suffix.Length..], suffix)) continue;
            files.Add(await held.ReadAsync(path, ct).ConfigureAwait(false) ?? throw new IOException("a listed file disappeared"));
        }
        ct.ThrowIfCancellationRequested();
        return files;
    }

    public Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct) =>
        writes.RetryAsync(() => hal.EnvironmentAsync(writes.Deadline, ct), ct);

    public async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        if (retired.IsCancellationRequested) return new(Fault.GroupEnded, "the run is closing");
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct, retired.Token);
        var token = opening.Token;
        token.ThrowIfCancellationRequested();
        var request = new Registration(this);
        send(request);
        var name = await request.Task.WaitAsync(writes.Lease, writes.Clock, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var group = await writes.RetryAsync(() => hal.OpenGroupAsync(name, writes.Deadline, cancel: token), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!group.Done) return new(group.Fault, group.Reason);
        lock (launches)
        {
            token.ThrowIfCancellationRequested();
            opened ??= writes.Clock.GetTimestamp();
            place?.Track(name);
        }
        var exit = routes.Expect(agent.Consumer, name);
        ProgramStarted? started = null;
        try
        {
            token.ThrowIfCancellationRequested();
            var start = await writes.RetryAsync(() => hal.StartAsync(program, args, folder, env, writes.Deadline,
                group: name, tell: writes.Handle.Consumer, cancel: token), token).ConfigureAwait(false);
            started = start.Value;
            if (started is null) token.ThrowIfCancellationRequested();
            else exits[started.Tree] = exit;
            return start;
        }
        finally
        {
            if (started is null) routes.Forget(agent.Consumer, name);
        }
    }

    public async Task<int> EndedAsync(string tree, CancellationToken ct)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct, detached);
        return await exits[tree].Read(waiting.Token).ConfigureAwait(false);
    }

    public Task<CallResult> StopAsync(string tree, CancellationToken ct) =>
        detached.IsCancellationRequested ? Task.FromCanceled<CallResult>(detached) : writes.RetryAsync(() => hal.StopAsync(tree, writes.Deadline, ct), ct);

    public Task<CallResult> KillAsync(string tree, CancellationToken ct) =>
        detached.IsCancellationRequested ? Task.FromCanceled<CallResult>(detached) : writes.RetryAsync(() => hal.KillAsync(tree, writes.Deadline, ct), ct);
}

public sealed partial class RuntimeService
{
    async Task<GroupUsage?> EndLaunchAsync(string name, CancellationToken until, DateTimeOffset? recovery = null, Ticket? place = null)
    {
        var hal = new HalClient(handle);
        var deadline = recovery ?? writes.Deadline;
        async Task<CallResult<GroupUsage>> End()
        {
            until.ThrowIfCancellationRequested();
            using var bound = new CancellationTokenSource(policy.Ending, clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(until, bound.Token);
            var token = linked.Token;
            try { return await hal.EndGroupAsync(name, deadline, token).WaitAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (bound.IsCancellationRequested) { return new(Fault.TimedOut); }
        }
        var result = await writes.RetryAsync(End, until, deadline,
            repeat: r => !r.Done && r.Fault is not (Fault.Refused or Fault.Denied or Fault.BadName)).ConfigureAwait(false);
        if (!result.Done) throw new FactRefused(result.Reason);
        place?.Finished(name);
        return result.Value;
    }
}
