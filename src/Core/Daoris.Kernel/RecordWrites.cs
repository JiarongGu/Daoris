namespace Daoris.Kernel;

/// <summary>Retry one rolled-back write or an explicitly repeatable reply.
/// Deferring returns no result and gives the callback the delay and the original deadline for resuming the write.</summary>
public sealed record RecordWrites(Handle Handle, TimeProvider Clock, TimeSpan Lease, TimeSpan Backoff)
{
    public sealed class Expired() : TimeoutException("the record write lease expired");

    public DateTimeOffset Deadline => Clock.GetUtcNow() + Lease;

    /// <summary>How long to leave another service alone after so many failures in a row: the backoff, doubled each time, up to a minute.</summary>
    public TimeSpan Pause(int failures) =>
        TimeSpan.FromTicks(Math.Min(Backoff.Ticks << Math.Clamp(failures - 1, 0, 16), TimeSpan.TicksPerMinute));

    /// <summary>Keep a take until its owner finishes. A stale receipt or failed renewal ends its work.</summary>
    public async Task RenewAsync(Read read, CancellationToken until, bool retry, Action? lost = null)
    {
        Task<Sent> Renew() => Handle.Renew(read.Receipt);
        try
        {
            for (var wait = read.RenewAfter(Clock.GetUtcNow()); !until.IsCancellationRequested; wait = Lease / 2)
            {
                await Task.Delay(wait, Clock, until).ConfigureAwait(false);
                var sent = await (retry ? RetryAsync(Renew, until) : Renew()).ConfigureAwait(false);
                if (sent.Verdict != Verdict.Admitted) break;
            }
        }
        catch (OperationCanceledException) when (until.IsCancellationRequested) { }
        finally { if (!until.IsCancellationRequested) lost?.Invoke(); }
    }

    public async Task<T> RetryAsync<T>(Func<Task<T>> write, CancellationToken until = default, DateTimeOffset? deadline = null, Predicate<T>? repeat = null) =>
        (await TryAsync(write, until, deadline, repeat).ConfigureAwait(false))!;

    public async Task<T?> TryAsync<T>(Func<Task<T>> write, CancellationToken until, DateTimeOffset? deadline,
        Predicate<T>? repeat = null, Action<Task, DateTimeOffset>? defer = null)
    {
        var by = deadline ?? Deadline;
        while (Clock.GetUtcNow() < by)
        {
            try
            {
                var result = await write().ConfigureAwait(false);
                if (repeat?.Invoke(result) != true) return result;
            }
            catch (Exception failure) when (Handle.IsTransient(failure)) { }
            if (Clock.GetUtcNow() + Backoff >= by) break;
            var delay = Task.Delay(Backoff, Clock, until);
            if (defer is not null) { defer(delay, by); return default; }
            await delay.ConfigureAwait(false);
            until.ThrowIfCancellationRequested();
        }
        until.ThrowIfCancellationRequested();
        throw new Expired();
    }

    public Task RetryAsync(Func<Task> write, CancellationToken until = default) =>
        RetryAsync(async () =>
        {
            await write().ConfigureAwait(false);
            return true;
        }, until);
}
