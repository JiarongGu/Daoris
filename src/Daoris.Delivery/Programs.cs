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

    async Task<Requirement> RunCheckAsync(Job job, CopyLease proof, Requirement pending, CancellationToken ct)
    {
        var check = pending.Check;
        var inherited = await OwedAsync(job, HalProtocol.Environment, async _ =>
            Read(await hal.EnvironmentAsync(writes.Deadline, ct)) ?? throw new IOException("No environment."), ct);
        var env = new Dictionary<string, string>(inherited.Where(e => !e.Key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);
        if (path is not null) env["PATH"] = path;
        var span = TimeSpan.FromMinutes(check.Minutes);
        var demand = new Demand(Demand.ProgramKind, check.Name, job.Source.Repository, job.Source.Session, Span: span);
        var (ticket, grant) = await OwedAsync(job, AdmissionService.Ask, async _ =>
        {
            var place = await AdmissionService.AskAsync(Handle, demand, writes.Deadline, ct);
            try { return (place, await place.Granted.WaitAsync(ct)); }
            catch { place.Dispose(); throw; }
        }, ct);
        using var held = ticket;
        using var deadline = new CancellationTokenSource(grant.Bound ?? span, writes.Clock);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, ct);
        var until = bound.Token;
        var group = $"check-{Guid.NewGuid():N}";
        long? began = null;
        var recording = TimeSpan.Zero;
        GroupUsage? usage;
        var result = pending;
        await RecordAsync(job, Opening, group, check.Name);
        try
        {
            await OwedAsync(job, HalProtocol.OpenGroup, async _ =>
                Read(await hal.OpenGroupAsync(group, writes.Deadline, cancel: until)) ?? throw new IOException("No group."), until);
            began = writes.Clock.GetTimestamp();
            ticket.Track(group);
            until.ThrowIfCancellationRequested();
            await RecordAsync(job, Launch, pending with { State = "running" });
            result = await ExecuteAsync(job, pending, proof.Path, group, env, until);
            // Group settlement may need another service instance. Commit the
            // exit and evidence first and exclude that write from the sample.
            var before = writes.Clock.GetTimestamp();
            await ResultAsync(job, result);
            recording = writes.Clock.GetElapsedTime(before);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return await ResultAsync(job, pending with { State = "notRun", Reason = "Grant expired before launch." });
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
        Dictionary<string, string> env, CancellationToken until)
    {
        var argv = pending.Check.Arguments();
        // The exit notice can beat the start continuation. There is one tree per group.
        var exit = exits[group] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var reply = await OwedAsync(job, HalProtocol.Start, async _ =>
            {
                var answer = await hal.StartAsync(argv[0], argv[1..], folder, env, writes.Deadline, group, cancel: until);
                if (answer.Fault is not (Fault.NotFound or Fault.NotRunnable or Fault.BadName or Fault.Unrepresentable or
                    Fault.NoWorkingFolder or Fault.Denied)) Read(answer);
                return answer;
            }, until);
            if (reply.Value is not { Streams: { } streams } program)
                return pending with { State = "notRun", Reason = $"{reply.Fault}: {reply.Reason}" };
            using (streams)
            {
                streams.Input.Close();
                var output = new StringBuilder();
                var error = new StringBuilder();
                using var drain = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
                var pipes = Task.WhenAll(DrainAsync(streams.Output, output, drain.Token), DrainAsync(streams.Error, error, drain.Token));
                string? failure = null;
                try
                {
                    await RecordAsync(job, Checked, pending with { State = "running" });
                    await Task.WhenAll(pipes, exit.Task).WaitAsync(until);
                    var message = await exit.Task;
                    var code = (message.Attrs["code"] as Value.Number)?.V;
                    if (message.Subject != program.Tree || message.Attrs["end"] != Value.Of("Finished") || code != 0)
                        failure = $"{argv[0]} exited {code}.";
                }
                catch (OperationCanceledException) when (until.IsCancellationRequested)
                {
                    failure = "Program timed out.";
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
                }
                catch (IOException e) { failure = e.Message; }
                return pending with { State = failure is null ? "passed" : "failed", Reason = failure,
                    Output = failure is null ? null : $"{output}\n{error}" };
            }
        }
        finally { exits.TryRemove(group, out _); }
    }

    static async Task DrainAsync(Stream stream, StringBuilder text, CancellationToken until)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var buffer = new char[4096];
        while (await reader.ReadAsync(buffer, until) is var count && count != 0)
            text.Append(buffer, 0, count);
    }
}
