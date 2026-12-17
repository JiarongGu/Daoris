using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // A claim owns the reservation until answered or withdrawn. A service
    // deadline ends one attempt, so renew the claim independently of it.
    sealed class Claim(Read read)
    {
        internal readonly Read Read = read;
        readonly CancellationTokenSource finished = CancellationTokenSource.CreateLinkedTokenSource(read.Ended);
        internal CancellationToken Until => finished.Token;
        internal void Stop() { finished.Cancel(); finished.Dispose(); }
    }

    readonly Dictionary<string, Claim> claims = [];

    void BeginClaim(string id, Read read)
    {
        var claim = claims[id] = new(read);
        pending.Add(WatchClaimAsync(id, read, claim.Until));
    }

    async Task<Outcome> WatchClaimAsync(string id, Read read, CancellationToken until)
    {
        try
        {
            var wait = read.RenewAfter(writes.Clock.GetUtcNow());
            while (true)
            {
                await Task.Delay(wait, writes.Clock, until);
                if ((await Handle.Renew(read.Receipt)).Verdict != Verdict.Admitted) break;
                wait = writes.Lease / 2;
            }
        }
        catch (OperationCanceledException) when (until.IsCancellationRequested) { }
        return new(id, read.Message.Seq, null);
    }

    async Task WithdrawAsync(BoardItem task)
    {
        var call = task.Owed.Single();
        if (!InFlight(call)) { await UnstaffedAsync(task); return; }
        await writes.RetryAsync(() =>
        {
            using var unit = Handle.BeginUnit();
            unit.Withdraw(call.Key);
            return unit.CommitAsync();
        });
    }

    static Message StartRequest(BoardItem task, Call call)
    {
        var copy = task.Copy!;
        var attrs = Attrs.None.With("role", task.Role).With("folder", copy.Path)
            .With("repository", task.Repository).With("lease", copy.Id);
        if (task.Workspace is not null) attrs = attrs.With("workspace", task.Workspace);
        if (task.Retrospective is not null)
            attrs = attrs.With("readOnly", "true").With("readerDoors", Value.List([Records.RecordService.Name, "status"]));
        var brief = call.Text + "\n\n" + Delivery.Submission.Dependencies(task.Coverage, task.Affected);
        return new(Start, task.Id) { Re = task.Claim, Body = brief, Attrs = attrs };
    }

    async Task StartedAsync(BoardItem task, string holder)
    {
        var change = new Message(Claimed, task.Id) { Re = task.Claim, Body = holder };
        if (claims.Remove(task.Id, out var claim))
        {
            claim.Stop();
            await AnswerAsync(claim.Read, board.After(change), change);
        }
        else await RecordAsync(change);
        await SettleAsync(task.Id);
    }

    // A take that won the race with cancellation still owes its checkout.
    // A checkout used by a previous writer stays on the task.
    async Task UnstaffedAsync(BoardItem task)
    {
        await RecordAsync(task.Fresh && task.Copy is not null
            ? new(Returning, task.Id) { Body = "ready" } : new(Released, task.Id));
        if (claims.Remove(task.Id, out var claim))
        {
            claim.Stop();
            await RefuseAsync(claim.Read, "The claim was stopped.");
        }
    }
}
