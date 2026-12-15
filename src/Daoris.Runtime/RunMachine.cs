using System.Collections.Concurrent;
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

    Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct);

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
    readonly ConcurrentDictionary<(long, string), TaskCompletionSource<int>> pending = new();

    public Task<int> Expect(long owner, string launch)
    {
        var exit = pending[(owner, launch)] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return exit.Task;
    }

    public void Forget(long owner, string launch) => pending.TryRemove((owner, launch), out _);

    public void Ended(long owner, string tree, int code)
    {
        var slash = tree.LastIndexOf('/');
        if (slash > 0 && pending.TryRemove((owner, tree[..slash]), out var exit)) exit.SetResult(code);
    }
}

sealed class RunMachine(Handle agent, long runtime, RunExits routes, CancellationToken detached, TimeProvider clock, TimeSpan lease,
    Action<object> send, Func<string, Task> end) : IMachine
{
    readonly HalClient hal = new(agent);
    readonly ConcurrentDictionary<string, Task<int>> exits = new();
    readonly CancellationTokenSource retired = new();
    readonly List<string> launches = [];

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

    public void Seal() => retired.Cancel();
    public bool Sealed => retired.IsCancellationRequested;

    internal static bool Cancelled(IMachine machine, CancellationToken ct) =>
        ct.IsCancellationRequested || machine is RunMachine run && run.retired.IsCancellationRequested;

    public async Task SettleAsync()
    {
        Seal();
        await Task.WhenAll(launches.ToArray().Select(Settle)).ConfigureAwait(false);

        async Task Settle(string name)
        {
            await end(name).ConfigureAwait(false);
            lock (launches) launches.Remove(name);
        }
    }

    DateTimeOffset Deadline => clock.GetUtcNow() + lease;

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
        hal.StatAsync(path, Deadline, cancel: ct);

    public async Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct)
    {
        using var held = StreamRun.Value(await hal.OpenLeaseAsync(folder, Deadline, cancel: ct).ConfigureAwait(false));
        return await ReadFromAsync(held, suffix, ct).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<byte[]>> ReadFromAsync(ILease held, string suffix, CancellationToken ct)
    {
        // Keep the lease and the opening drain attached to an operation already in flight.
        ct.ThrowIfCancellationRequested();
        if (await held.StatAsync("").ConfigureAwait(false) is null) return [];
        ct.ThrowIfCancellationRequested();
        var files = new List<byte[]>();
        foreach (var (path, entry) in await held.ListAsync().ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            if (entry.Folder || !path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            files.Add(await held.ReadAsync(path, ct).ConfigureAwait(false) ?? throw new IOException("a listed file disappeared"));
        }
        ct.ThrowIfCancellationRequested();
        return files;
    }

    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct) =>
        hal.EnvironmentAsync(Deadline, ct);

    public async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        if (retired.IsCancellationRequested) return new(Fault.GroupEnded, "the run is closing");
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct, retired.Token);
        var token = opening.Token;
        token.ThrowIfCancellationRequested();
        var request = new Registration(this);
        send(request);
        var name = await request.Task.WaitAsync(lease, clock, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var group = await hal.OpenGroupAsync(name, Deadline, cancel: token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!group.Done) return new(group.Fault, group.Reason);
        var exit = routes.Expect(agent.Consumer, name);
        ProgramStarted? started = null;
        try
        {
            var start = await hal.StartAsync(program, args, folder, env, Deadline, group: name, tell: runtime, cancel: token).ConfigureAwait(false);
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
        var code = await exits[tree].WaitAsync(waiting.Token).ConfigureAwait(false);
        exits.TryRemove(tree, out _);
        return code;
    }

    public Task<CallResult> StopAsync(string tree, CancellationToken ct) => hal.StopAsync(tree, Deadline, ct);

    public Task<CallResult> KillAsync(string tree, CancellationToken ct) => hal.KillAsync(tree, Deadline, ct);
}
