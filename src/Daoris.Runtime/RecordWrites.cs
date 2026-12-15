using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>Retry a single rolled-back bus write. A service reply, refusal handler,
/// fold or driver action may have effects of its own and stays outside the retry.</summary>
sealed record RecordWrites(Handle Handle, TimeProvider Clock, TimeSpan Lease, TimeSpan Backoff)
{
    public DateTimeOffset Deadline => Clock.GetUtcNow() + Lease;

    public async Task<T> RetryAsync<T>(Func<Task<T>> write, CancellationToken until = default)
    {
        var deadline = Deadline;
        while (true)
        {
            try { return await write().ConfigureAwait(false); }
            catch (Exception failure) when (Handle.IsTransient(failure))
            {
                // A caller can have less than a service lease left, in particular
                // when replay has already waited for proof from several groups.
                if (Clock.GetUtcNow() + Backoff >= deadline) throw;
                await Task.Delay(Backoff, Clock, until).ConfigureAwait(false);
                until.ThrowIfCancellationRequested();
                if (Clock.GetUtcNow() >= deadline) throw;
            }
        }
    }

    public Task RetryAsync(Func<Task> write, CancellationToken until = default) =>
        RetryAsync(async () =>
        {
            await write().ConfigureAwait(false);
            return true;
        }, until);
}
