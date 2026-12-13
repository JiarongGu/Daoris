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

sealed class RunMachine(Handle agent, TimeProvider clock, TimeSpan lease) : IMachine
{
    readonly HalClient hal = new(agent);
    readonly Lock gate = new();
    readonly Dictionary<string, int> exits = [];
    Task? reading;

    public Handle Agent => agent;

    DateTimeOffset Deadline => clock.GetUtcNow() + lease;

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
        hal.StatAsync(path, Deadline, cancel: ct);

    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct) =>
        hal.EnvironmentAsync(Deadline, ct);

    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct) =>
        hal.StartAsync(program, args, folder, env, Deadline, cancel: ct);

    // The consumer outlives a run. A cancelled waiter leaves its read for the next waiter on that consumer.
    public async Task<int> EndedAsync(string tree, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            Task next;
            lock (gate)
            {
                if (exits.Remove(tree, out var code)) return code;
                if (reading is null || reading.IsCompleted) reading = ReadAsync();
                next = reading;
            }
            await next.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    async Task ReadAsync()
    {
        var read = await agent.ReadAsync().ConfigureAwait(false) ?? throw new ObjectDisposedException(nameof(Handle));
        var message = read.Message.Message;
        if (read.Receipt != 0) await agent.Acknowledge(read.Receipt).ConfigureAwait(false);
        if (message.Kind == HalProtocol.ProcEnded && message.Attrs[HalProtocol.AttrNames.Tree] is Value.Text tree
            && message.Attrs[HalProtocol.AttrNames.Code] is Value.Number code)
        {
            lock (gate) exits.Add(tree.V, (int)code.V);
        }
    }

    public Task<CallResult> StopAsync(string tree, CancellationToken ct) => hal.StopAsync(tree, Deadline, ct);

    public Task<CallResult> KillAsync(string tree, CancellationToken ct) => hal.KillAsync(tree, Deadline, ct);
}
