using System.Collections.Concurrent;
using System.Text;
using Daoris.Admission;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Delivery;

public sealed partial class DeliveryService
{
    readonly ConcurrentDictionary<string, TaskCompletionSource<Message>> exits = [];

    void Exited(Message message)
    {
        var slash = message.Subject.LastIndexOf('/');
        if (slash > 0 && message.Attrs[HalProtocol.AttrNames.For] == Value.Of(Handle.Consumer))
            exits.GetValueOrDefault(message.Subject[..slash])?.TrySetResult(message);
    }

    static T? Read<T>(CallResult<T> reply) where T : class =>
        reply.Fault is { } fault ? throw new HalFault(fault, $"{fault}: {reply.Reason}") : reply.Value;

    Task<GroupUsage?> EndAsync(Job job, string group) =>
        OwedAsync(job, HalProtocol.EndGroup, async _ => Read(await hal.EndGroupAsync(group, writes.Deadline, closing.Token)), closing.Token);

    async Task<Requirement> RunProgramAsync(Job job, string folder, Requirement pending, CancellationToken ct,
        Func<CancellationToken, Task<bool>>? launch = null, string[]? arguments = null, string? landLock = null)
    {
        var check = pending.Check;
        Task<Requirement> Interrupted(Requirement r) => launch is null ? ResultAsync(job, r) : Task.FromResult(r);
        var inherited = await OwedAsync(job, HalProtocol.Environment, async _ =>
            Read(await hal.EnvironmentAsync(writes.Deadline, ct)) ?? throw new IOException("No environment."), ct);
        var env = new Dictionary<string, string>(inherited.Where(e => !e.Key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);
        if (path is not null) env["PATH"] = path;
        if (landLock is not null) env["DAORIS_LAND_LOCK"] = landLock;
        else env.Remove("DAORIS_LAND_LOCK");
        var span = TimeSpan.FromMinutes(check.Minutes);
        var demand = new Demand(Demand.ProgramKind, check.Name, job.Source.Repository, job.Source.Session, Span: span);
        var (ticket, grant) = await OwedAsync(job, AdmissionService.Ask, async _ =>
        {
            var place = await AdmissionService.AskAsync(Handle, demand, writes.Deadline, ct);
            try { return (place, await place.Granted.WaitAsync(ct)); }
            catch { place.Dispose(); throw; }
        }, ct);
        using var held = ticket;
        var admitted = writes.Clock.GetTimestamp();
        var allowance = grant.Bound ?? span;
        using var deadline = new CancellationTokenSource(allowance, writes.Clock);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, ct);
        var until = bound.Token;
        var group = $"check-{Guid.NewGuid():N}";
        long? began = null;
        var recording = TimeSpan.Zero;
        GroupUsage? usage;
        var result = pending;
        try
        {
            await RecordAsync(job, Opening, group, launch is null ? check.Key : null, until);
            await OwedAsync(job, HalProtocol.OpenGroup, async _ =>
                Read(await hal.OpenGroupAsync(group, writes.Deadline, cancel: until)) ?? throw new IOException("No group."), until);
            began = writes.Clock.GetTimestamp();
            ticket.Track(group);
            // The running fact is the launch boundary, including for a process
            // that exits before its start answer reaches this worker.
            if (launch is null) await RecordAsync(job, Checked, pending with { State = "running" }, until: until);
            else if (!await launch(until)) return pending;
            if (writes.Clock.GetElapsedTime(admitted) >= allowance) deadline.Cancel();
            until.ThrowIfCancellationRequested();
            result = await ExecuteAsync(job, pending, folder, group, env, until, arguments);
            if (result.Interrupted) return await Interrupted(result);
            // Group settlement may need another service instance. Commit the
            // exit and evidence first and exclude that write from the sample.
            var before = writes.Clock.GetTimestamp();
            if (writes.Clock.GetElapsedTime(admitted, before) >= allowance) deadline.Cancel();
            if (launch is null) await RecordAsync(job, Checked, result, until: until);
            recording = writes.Clock.GetElapsedTime(before);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return await Interrupted(pending with { State = "notRun", Reason = "Grant expired.", Interrupted = true });
        }
        catch (RecordWrites.Expired e)
        {
            return await Interrupted(result with { State = "notRun", Reason = e.Message, Interrupted = true });
        }
        finally
        {
            usage = await EndAsync(job, group);
            ticket.Finished(group);
        }
        var elapsed = began is { } start ? writes.Clock.GetElapsedTime(start) - recording : TimeSpan.Zero;
        if (result.State == "passed" && usage is not null && elapsed > TimeSpan.Zero)
            ticket.Learn(check.Name, new(usage.MemoryPeak, usage.Processor / elapsed));
        return result;
    }

    async Task<Requirement> ExecuteAsync(Job job, Requirement pending, string folder, string group,
        Dictionary<string, string> env, CancellationToken until, string[]? arguments)
    {
        var argv = arguments ?? pending.Check.Arguments();
        // The exit notice can beat the start continuation. There is one tree per group.
        var exit = exits[group] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // Hal can lose the answer after the program has written into the proof.
            // Even a transient start failure must go back through Copies.
            CallResult<ProgramStarted> reply;
            try { reply = await hal.StartAsync(argv[0], argv[1..], folder, env, writes.Deadline, group, cancel: until); }
            catch (Exception e) when (e is not ObjectDisposedException)
            {
                return pending with { State = "notRun", Reason = e.Message, Interrupted = true };
            }
            if (reply.Value is not { Streams: { } streams } program)
            {
                until.ThrowIfCancellationRequested();
                var refused = reply.Fault is Fault.NotFound or Fault.NotRunnable or Fault.BadName or Fault.Unrepresentable
                    or Fault.NoWorkingFolder or Fault.Denied;
                return pending with { State = "notRun", Reason = $"{reply.Fault}: {reply.Reason}", Interrupted = !refused };
            }
            using (streams)
            {
                streams.Input.Close();
                var output = new List<string>();
                using var drain = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
                var pipes = Task.WhenAll(DrainAsync(streams.Output, output, drain.Token), DrainAsync(streams.Error, output, drain.Token));
                Requirement Failed(string reason, bool interrupted) => pending with
                    { State = "failed", Reason = reason, Output = string.Join('\n', output), Interrupted = interrupted };
                try
                {
                    await Task.WhenAll(pipes, exit.Task).WaitAsync(until);
                    until.ThrowIfCancellationRequested();
                    var message = await exit.Task;
                    var code = (message.Attrs["code"] as Value.Number)?.V;
                    if (message.Subject != program.Tree || message.Attrs["end"] != Value.Of("Finished") || code is null)
                        return Failed($"Interrupted while watching {argv[0]}.", true);
                    return code == 0 ? pending with { State = "passed" } : Failed($"{argv[0]} exited {code}.", false);
                }
                catch (OperationCanceledException) when (until.IsCancellationRequested)
                {
                    await OwedAsync(job, HalProtocol.KillGroup, async _ =>
                    {
                        var killed = await hal.KillGroupAsync(group, writes.Deadline, closing.Token);
                        if (killed.Fault is { } fault and not Fault.NotFound) throw new HalFault(fault, killed.Reason);
                        return true;
                    }, closing.Token);
                    using var limit = new CancellationTokenSource(writes.Lease, writes.Clock);
                    using var stop = limit.Token.Register(drain.Cancel);
                    try { await pipes; }
                    catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
                    if (job.Stop.IsCancellationRequested)
                        return pending with { State = "notRun", Reason = "Stopped during execution.", Interrupted = true };
                    return Failed("Program timed out.", true);
                }
                catch (Exception e) when (e is IOException or ObjectDisposedException) { return Failed(e.Message, true); }
            }
        }
        finally { exits.TryRemove(group, out _); }
    }

    static async Task DrainAsync(Stream stream, List<string> output, CancellationToken until)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        while (await reader.ReadLineAsync(until) is { } line)
            lock (output) output.Add(line);
    }
}
