using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The environments of the sites accounts live at, read through Hal (note 102). A stopped one takes seconds to start. Whoever asks for the same
/// one meanwhile waits for that reading, so it holds up one of Hal's acts and never several.</summary>
sealed class SiteEnvironments(RecordWrites writes, CancellationToken closing)
{
    readonly HalClient hal = new(writes.Handle);
    readonly Lock gate = new();
    readonly Dictionary<string, Task<CallResult<ProgramEnvironment>>> reading = [];

    /// <summary>The site as Hal last read it, or read <paramref name="again"/>, as after a program was installed there.</summary>
    public Task<CallResult<ProgramEnvironment>> ReadAsync(string site, bool again, CancellationToken ct)
    {
        Task<CallResult<ProgramEnvironment>>? pending;
        lock (gate)
            if (!reading.TryGetValue(site, out pending) || pending.IsCompleted)
                reading[site] = pending = Task.Run(() => writes.RetryAsync(() => hal.EnvironmentAsync(writes.Deadline, closing, site, again), closing), closing);
        return pending.WaitAsync(ct);
    }

    public async Task<ProgramSites?> ListAsync(CancellationToken ct) =>
        (await writes.RetryAsync(() => hal.SitesAsync(writes.Deadline, ct), ct).ConfigureAwait(false)).Value;
}
