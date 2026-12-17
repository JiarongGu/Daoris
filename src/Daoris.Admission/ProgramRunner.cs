using System.Collections.Concurrent;
using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Admission;

/// <summary>One admitted program per Hal group. The owning service supplies the stream
/// protocol and any facts required before launch or cleanup.</summary>
public sealed class ProgramRunner(RecordWrites writes, CancellationTokenSource lifetime, bool acknowledgeExitFirst)
{
    readonly CancellationToken closing = lifetime.Token;
    readonly HalClient hal = new(writes.Handle);
    readonly ConcurrentDictionary<string, TaskCompletionSource<Message>> exits = [];
    readonly List<Task> workers = [];

    // Split at whitespace outside double quotes. Preserve an empty quoted argument.
    public static string[]? Arguments(string command)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var quoted = false;
        var started = false;
        foreach (var c in command)
        {
            if (c == '"') { quoted = !quoted; started = true; }
            else if (char.IsWhiteSpace(c) && !quoted) { if (started) words.Add(word.ToString()); word.Clear(); started = false; }
            else { word.Append(c); started = true; }
        }
        if (quoted) return null;
        if (started) words.Add(word.ToString());
        return words.Count == 0 || string.IsNullOrWhiteSpace(words[0]) ? [] : [.. words];
    }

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

    // A service with its own direct reader acknowledges the exit in that reader.
    public void Ended(Message message)
    {
        var slash = message.Subject.LastIndexOf('/');
        if (message.Kind == HalProtocol.ProcEnded && slash > 0 && message.Attrs[HalProtocol.AttrNames.For] == Value.Of(writes.Handle.Consumer))
            exits.GetValueOrDefault(message.Subject[..slash])?.TrySetResult(message);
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

    public Task<IReadOnlyDictionary<string, string>> EnvironmentAsync(CancellationToken ct, Retrying? report = null) =>
        RetryAsync(HalProtocol.Environment, async () =>
            (await hal.EnvironmentAsync(writes.Deadline, ct).ConfigureAwait(false)).OrThrow() ?? throw new IOException("No environment."), ct, report);

    public async Task<T> RunAsync<T>(Demand demand, string prefix, Func<ProgramRun, Task<T>> execute, CancellationToken ct,
        Func<string, CancellationToken, Task>? opening = null, Retrying? report = null, long? forReceipt = null)
    {
        if (demand is not { Kind: Demand.ProgramKind, Span: { } span }) throw new ArgumentException("A program needs a run budget.");
        var (ticket, grant) = await RetryAsync(AdmissionService.Ask, async () =>
        {
            var place = await AdmissionService.AskAsync(writes.Handle, demand, writes.Deadline, ct, forReceipt).ConfigureAwait(false);
            try { return (place, await place.Granted.WaitAsync(ct).ConfigureAwait(false)); }
            catch { place.Dispose(); throw; }
        }, ct, report).ConfigureAwait(false);
        using var held = ticket;
        var allowance = grant.Bound ?? span;
        var admitted = writes.Clock.GetTimestamp();
        using var deadline = new CancellationTokenSource(allowance, writes.Clock);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, ct);
        var until = bound.Token;
        var group = $"{prefix}-{Guid.NewGuid():N}";
        var exit = exits[group] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = new ProgramRun(writes, hal, group, exit.Task, until, deadline, admitted, allowance, forReceipt);
        GroupUsage? usage;
        T result;
        try
        {
            if (opening is not null) await opening(group, until).ConfigureAwait(false);
            await RetryAsync(HalProtocol.OpenGroup, async () =>
                (await hal.OpenGroupAsync(group, writes.Deadline, cancel: until).ConfigureAwait(false)).OrThrow()
                    ?? throw new IOException("No group."), until, report).ConfigureAwait(false);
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
            try { usage = await EndAsync(group, deadline.Token, report).ConfigureAwait(false); }
            finally { ticket.Finished(group); }
        }
        if (usage is not null && run.Elapsed > TimeSpan.Zero)
            ticket.Learn(demand.Key, new(usage.MemoryPeak, usage.Processor / run.Elapsed));
        return result;
    }

    async Task<GroupUsage?> EndAsync(string group, CancellationToken expiry, Retrying? report)
    {
        // A timeout still needs one end to kill the tree. Only a live grant pays for retries.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(closing, expiry);
        async Task<GroupUsage?> End(CancellationToken ct) =>
            (await hal.EndGroupAsync(group, writes.Deadline, ct).WaitAsync(ct).ConfigureAwait(false)).OrThrow();
        try
        {
            if (expiry.IsCancellationRequested) return await End(closing).ConfigureAwait(false);
            return await RetryAsync(HalProtocol.EndGroup, () => End(stop.Token), stop.Token, report).ConfigureAwait(false);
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
    long began;

    internal ProgramRun(RecordWrites writes, HalClient hal, string group, Task<Message> exit, CancellationToken until,
        CancellationTokenSource deadline, long admitted, TimeSpan allowance, long? receipt)
    {
        (this.writes, this.hal, Group, this.exit, Until) = (writes, hal, group, exit, until);
        (this.deadline, this.admitted, this.allowance, this.receipt) = (deadline, admitted, allowance, receipt);
    }

    public string Group { get; }
    public CancellationToken Until { get; }
    internal TimeSpan Elapsed { get; private set; }

    public void CheckGrant()
    {
        if (writes.Clock.GetElapsedTime(admitted) >= allowance) deadline.Cancel();
        Until.ThrowIfCancellationRequested();
    }

    public Task<CallResult<ProgramStarted>> StartAsync(string[] argv, string folder, IReadOnlyDictionary<string, string> environment)
    {
        CheckGrant();
        began = writes.Clock.GetTimestamp();
        return hal.StartAsync(argv[0], argv[1..], folder, environment, writes.Deadline, Group, cancel: Until, forReceipt: receipt);
    }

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
