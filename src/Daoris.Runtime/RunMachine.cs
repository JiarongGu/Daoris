using System.Collections.Concurrent;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The calls a driver makes through Hal as the session. A replay supplies the same calls without a process.</summary>
public interface IMachine
{
    Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct);

    Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct);

    Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct);

    /// <summary>The exit code Hal tells the starter for this tree.</summary>
    Task<int> EndedAsync(string tree, CancellationToken ct);

    Task<CallResult> StopAsync(string tree, CancellationToken ct);

    Task<CallResult> KillAsync(string tree, CancellationToken ct);
}

sealed class RunMachine(Handle agent, long runtime, CancellationToken detached, TimeProvider clock, TimeSpan lease) : IMachine
{
    readonly HalClient hal = new(agent);
    readonly ConcurrentDictionary<string, TaskCompletionSource<int>> exits = new();

    public Handle Agent => agent;

    DateTimeOffset Deadline => clock.GetUtcNow() + lease;

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
        hal.StatAsync(path, Deadline, cancel: ct);

    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct) =>
        hal.EnvironmentAsync(Deadline, ct);

    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct) =>
        hal.StartAsync(program, args, folder, env, Deadline, tell: runtime, cancel: ct);

    TaskCompletionSource<int> Exit(string tree) => exits.GetOrAdd(tree, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

    public void Ended(string tree, int code) => Exit(tree).TrySetResult(code);

    public async Task<int> EndedAsync(string tree, CancellationToken ct)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct, detached);
        var code = await Exit(tree).Task.WaitAsync(waiting.Token).ConfigureAwait(false);
        exits.TryRemove(tree, out _);
        return code;
    }

    public Task<CallResult> StopAsync(string tree, CancellationToken ct) => hal.StopAsync(tree, Deadline, ct);

    public Task<CallResult> KillAsync(string tree, CancellationToken ct) => hal.KillAsync(tree, Deadline, ct);
}
