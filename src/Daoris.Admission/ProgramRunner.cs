using System.Collections.Concurrent;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Admission;

/// <summary>One admitted program per Hal group. The owning service supplies the stream
/// protocol and any facts required before launch or cleanup.</summary>
public sealed class ProgramRunner(RecordWrites writes, CancellationTokenSource lifetime, bool acknowledgeExitFirst)
{
    readonly CancellationToken closing = lifetime.Token;
    readonly HalClient hal = new(writes.Handle);
    public HalClient Hal => hal;
    public DateTimeOffset Deadline => writes.Deadline;
    readonly ConcurrentDictionary<string, TaskCompletionSource<Message>> exits = [];
    readonly List<Task> workers = [];

    // Only the service reader adds workers, including jobs recovered before the first read.
    public void Track(Task worker) => workers.Add(worker);

    public async Task SuperviseAsync(Func<Read, Task> receive)
    {
        Task<Read?>? next = null;
        try
        {
            while (true)
            {
                next ??= writes.Handle.ReadAsync();
                var ready = await Task.WhenAny([next, .. workers]).ConfigureAwait(false);
                if (ready != next)
                {
                    workers.Remove(ready);
                    await ready.ConfigureAwait(false);
                    continue;
                }
                if (await next.ConfigureAwait(false) is not { } read) break;
                next = null;
                if (read.Receipt == 0 || read.Request) await receive(read).ConfigureAwait(false);
                else await ExitAsync(read).ConfigureAwait(false);
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            lifetime.Cancel();
            try { await Task.WhenAll(workers).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            finally { lifetime.Dispose(); }
        }
    }

    async Task ExitAsync(Read read)
    {
        using var attachment = read.Attachment;
        // Delivery keeps its stop reader out of a rolled-back result write.
        // Plugins must see the exit while its grant still covers validation.
        Task Acknowledge() => writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt), closing);
        if (acknowledgeExitFirst) await Acknowledge().ConfigureAwait(false);
        Ended(read.Message.Message);
        if (!acknowledgeExitFirst) await Acknowledge().ConfigureAwait(false);
    }

    /// <summary>Wait for the end of one program by its tag, even in a group shared with other programs.</summary>
    public Task<Message> Ending(string tag) =>
        exits.GetOrAdd(tag, _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    public void Forget(string tag) => exits.TryRemove(tag, out _);

    // A service with its own direct reader acknowledges the exit in that reader.
    public void Ended(Message message)
    {
        if (message.Kind == HalProtocol.ProcEnded && message.Attrs[HalProtocol.AttrNames.For] == Value.Of(writes.Handle.Consumer)
            && message.Attrs[HalProtocol.AttrNames.Tag] is Value.Text tag)
            exits.GetValueOrDefault(tag.V)?.TrySetResult(message);
    }

    public delegate Task Retrying(string operation, string reason, CancellationToken until);

    // Only for work safe to repeat. A lost start answer never comes through this loop.
    public async Task<T> RetryAsync<T>(string operation, Func<Task<T>> call, CancellationToken ct, Retrying? report = null)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return await call().ConfigureAwait(false); }
            catch (Exception e) when (e is not ObjectDisposedException &&
                (e is IOException or InvalidOperationException or HalFault || writes.Handle.IsTransient(e)))
            {
                ct.ThrowIfCancellationRequested();
                if (report is not null) await report(operation, e.Message, ct).ConfigureAwait(false);
                await Task.Delay(writes.Backoff, writes.Clock, ct).ConfigureAwait(false);
            }
        }
    }

    public Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct, Retrying? report = null, string? site = null) =>
        RetryAsync(HalProtocol.Environment, async () =>
            (await hal.EnvironmentAsync(writes.Deadline, ct, site).ConfigureAwait(false)).OrThrow() ?? throw new IOException("No environment."), ct, report);

    /// <summary>Run one program from its grant to the end of its group. A demand without a span has no deadline: it ends by itself or with <paramref name="ct"/>.</summary>
    public async Task<T> RunAsync<T>(Demand demand, string prefix, Func<ProgramRun, Task<T>> execute, CancellationToken ct,
        Func<string, CancellationToken, Task>? opening = null, Retrying? report = null, long? forReceipt = null)
    {
        if (demand is not { Kind: Demand.ProgramKind }) throw new ArgumentException("Only a program runs here.");
        var (ticket, grant) = await RetryAsync(AdmissionService.Ask, async () =>
        {
            var place = await AdmissionService.AskAsync(writes.Handle, demand, writes.Deadline, ct, forReceipt).ConfigureAwait(false);
            try { return (place, await place.Granted.WaitAsync(ct).ConfigureAwait(false)); }
            catch { place.Dispose(); throw; }
        }, ct, report).ConfigureAwait(false);
        using var held = ticket;
        var allowance = grant.Bound ?? demand.Span ?? Timeout.InfiniteTimeSpan;
        var admitted = writes.Clock.GetTimestamp();
        using var deadline = new CancellationTokenSource(allowance, writes.Clock);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, ct);
        var until = bound.Token;
        var group = $"{prefix}-{Guid.NewGuid():N}";
        var exit = exits[group] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = new ProgramRun(writes, hal, group, exit.Task, until, deadline, admitted, allowance, forReceipt,
            () => EndAsync(group, deadline.Token, report));
        GroupUsage? usage;
        T result;
        try
        {
            if (opening is not null) await opening(group, until).ConfigureAwait(false);
            await RetryAsync(HalProtocol.OpenGroup, async () =>
            {
                (await hal.OpenGroupAsync(group, writes.Deadline, until).ConfigureAwait(false)).Check();
                return true;
            }, until, report).ConfigureAwait(false);
            ticket.Track(group);
            result = await execute(run).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException($"{demand.Key} exceeded its grant.");
        }
        finally
        {
            bound.Cancel();
            exits.TryRemove(group, out _);
            // A failed end is tried again only while a grant pays for it. One without a deadline has as long as any other call.
            if (allowance == Timeout.InfiniteTimeSpan) deadline.CancelAfter(writes.Lease);
            try { usage = await EndAsync(group, deadline.Token, report).ConfigureAwait(false); }
            finally { ticket.Finished(group); }
        }
        if (Cost.Of([usage], run.Elapsed) is { } took) ticket.Learn(demand.Key, took);
        return result;
    }

    async Task<GroupUsage?> EndAsync(string group, CancellationToken expiry, Retrying? report)
    {
        // One end is always sent and seen through: the program runs, and holds its place, until its grace is over. Only a live grant pays for retries.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(closing, expiry);
        async Task<GroupUsage?> End() =>
            (await hal.EndGroupAsync(group, writes.Deadline, closing).WaitAsync(closing).ConfigureAwait(false)).OrThrow();
        try
        {
            if (expiry.IsCancellationRequested) return await End().ConfigureAwait(false);
            return await RetryAsync(HalProtocol.EndGroup, End, stop.Token, report).ConfigureAwait(false);
        }
        catch (Exception e) when (expiry.IsCancellationRequested && !closing.IsCancellationRequested &&
            (e is OperationCanceledException or HalFault || writes.Handle.IsTransient(e)))
        {
            return null;
        }
    }
}

/// <summary>Installed before start so even an immediate exit can be correlated with its tree.</summary>
public sealed class ProgramRun
{
    readonly RecordWrites writes;
    readonly HalClient hal;
    readonly Task<Message> exit;
    readonly CancellationTokenSource deadline;
    readonly long admitted;
    readonly TimeSpan allowance;
    readonly long? receipt;
    readonly Func<Task<GroupUsage?>> end;
    long began;

    internal ProgramRun(RecordWrites writes, HalClient hal, string group, Task<Message> exit, CancellationToken until,
        CancellationTokenSource deadline, long admitted, TimeSpan allowance, long? receipt, Func<Task<GroupUsage?>> end)
    {
        (this.writes, this.hal, Group, this.exit, Until, this.end) = (writes, hal, group, exit, until, end);
        (this.deadline, this.admitted, this.allowance, this.receipt) = (deadline, admitted, allowance, receipt);
    }

    public string Group { get; }
    public CancellationToken Until { get; }
    /// <summary>Hal's word that the program ended.</summary>
    public Task<Message> Exited => exit;
    internal TimeSpan Elapsed { get; private set; }

    public void CheckGrant()
    {
        if (allowance != Timeout.InfiniteTimeSpan && writes.Clock.GetElapsedTime(admitted) >= allowance) deadline.Cancel();
        Until.ThrowIfCancellationRequested();
    }

    public Task<CallResult<ProgramStarted>> StartAsync(string[] argv, string folder, IReadOnlyDictionary<string, string> environment, ProgramGrace grace, string? site = null)
    {
        CheckGrant();
        began = writes.Clock.GetTimestamp();
        return hal.StartAsync(argv[0], argv[1..], folder, environment, grace, writes.Deadline, Group, cancel: Until, forReceipt: receipt, tag: Group, site: site);
    }

    /// <summary>The code it ended with by itself, looked for after its output ended. None while it still runs or where something ended it.</summary>
    public async Task<double?> CodeAsync(TimeSpan within)
    {
        try { return await exit.WaitAsync(within, writes.Clock, Until).ConfigureAwait(false) is { } ended && ended.Attrs["end"] == Value.Of("Finished")
            ? (ended.Attrs["code"] as Value.Number)?.V : null; }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException) { return null; }
    }

    /// <summary>End the program now, its grace included, while its caller still reads what it says; none where that failed. The runner
    /// ends it however the work leaves.</summary>
    public Task<GroupUsage?> EndAsync() => end();

    public async Task<double?> ExitAsync(ProgramStarted program, Task pipes)
    {
        await Task.WhenAll(pipes, exit).WaitAsync(Until).ConfigureAwait(false);
        CheckGrant();
        var message = await exit.ConfigureAwait(false);
        return message.Subject == program.Tree && message.Attrs["end"] == Value.Of("Finished")
            ? (message.Attrs["code"] as Value.Number)?.V : null;
    }

    // Exclude result recording and cleanup. Only the caller can validate its output.
    public void Passed()
    {
        CheckGrant();
        Elapsed = writes.Clock.GetElapsedTime(began);
    }
}
