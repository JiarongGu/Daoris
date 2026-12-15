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
