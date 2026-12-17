using System.Text;
using Daoris.Admission;
using Daoris.Hal.Protocol;

namespace Daoris.Delivery;

public sealed partial class DeliveryService
{
    // A recovered proof or landing still owes its previous group, even across reader replacement.
    Task<GroupUsage?> EndAsync(Job job, string group) =>
        OwedAsync(job, HalProtocol.EndGroup, async _ => (await hal.EndGroupAsync(group, writes.Deadline, closing.Token)).OrThrow(), closing.Token);

    async Task<Requirement> RunProgramAsync(Job job, string folder, Requirement pending, CancellationToken ct,
        Func<CancellationToken, Task<bool>>? launch = null, string[]? arguments = null, string? landLock = null)
    {
        var check = pending.Check;
        Task<Requirement> Interrupted(Requirement r) => launch is null ? ResultAsync(job, r) : Task.FromResult(r);
        Task Retry(string operation, string reason, CancellationToken until) => RecordAsync(job, Retrying, operation, reason, until);
        Task OpeningGroup(string group, CancellationToken until) => RecordAsync(job, Opening, group, launch is null ? check.Key : null, until);
        var inherited = await programs.EnvironmentAsync(ct, Retry);
        var env = new Dictionary<string, string>(inherited.Where(e => !e.Key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);
        if (path is not null) env["PATH"] = path;
        if (landLock is not null) env["DAORIS_LAND_LOCK"] = landLock;
        else env.Remove("DAORIS_LAND_LOCK");
        var demand = new Demand(Demand.ProgramKind, check.Name, job.Source.Repository, job.Source.Session, Span: TimeSpan.FromMinutes(check.Minutes));
        var result = pending;
        try
        {
            return await programs.RunAsync(demand, "check", async run =>
            {
                // Commit the launch boundary before even an immediate exit can arrive.
                if (launch is null) await RecordAsync(job, Checked, pending with { State = "running" }, until: run.Until);
                else if (!await launch(run.Until)) return pending;
                result = await ExecuteAsync(job, pending, folder, run, env, arguments);
                if (result.Interrupted) return await Interrupted(result);
                if (result.State == "passed") run.Passed();
                // Recovery needs the evidence even if cleanup outlives this reader.
                if (launch is null) await RecordAsync(job, Checked, result, until: run.Until);
                return result;
            }, ct, OpeningGroup, Retry);
        }
        catch (RecordWrites.Expired e)
        {
            return await Interrupted(result with { State = "notRun", Reason = e.Message, Interrupted = true });
        }
        catch (TimeoutException)
        {
            return await Interrupted(pending with { State = "notRun", Reason = "Grant expired.", Interrupted = true });
        }
    }

    async Task<Requirement> ExecuteAsync(Job job, Requirement pending, string folder, ProgramRun run,
        Dictionary<string, string> env, string[]? arguments)
    {
        var argv = arguments ?? pending.Check.Arguments();
        // A lost start answer can mean the proof was already changed. Get a new proof before retrying.
        CallResult<ProgramStarted> reply;
        try { reply = await run.StartAsync(argv, folder, env); }
        catch (Exception e) when (e is not ObjectDisposedException)
        {
            return pending with { State = "notRun", Reason = e.Message, Interrupted = true };
        }
        if (reply.Value is not { Streams: { } streams } program)
        {
            run.CheckGrant();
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
                var code = await run.ExitAsync(program, pipes);
                if (code is null) return Failed($"Interrupted while watching {argv[0]}.", true);
                return code == 0 ? pending with { State = "passed", Output = string.Join('\n', output) }
                    : Failed($"{argv[0]} exited {code}.", false);
            }
            catch (OperationCanceledException) when (run.Until.IsCancellationRequested)
            {
                // Kill lets the pipes reach EOF. If it fails, keep what we read and let
                // the runner end the group without waiting for a writer still alive.
                try
                {
                    if (!(await hal.KillGroupAsync(run.Group, writes.Deadline, closing.Token)).Done) drain.Cancel();
                }
                catch (Exception e) when (Handle.IsTransient(e)) { drain.Cancel(); }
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

    static async Task DrainAsync(Stream stream, List<string> output, CancellationToken until)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        while (await reader.ReadLineAsync(until) is { } line)
            lock (output) output.Add(line);
    }
}
