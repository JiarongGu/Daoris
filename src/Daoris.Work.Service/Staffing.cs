using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;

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
        await writes.RenewAsync(read, until, retry: false);
        return new(id, read.Message.Seq, null);
    }

    async Task WithdrawAsync(BoardItem task)
    {
        var call = Job(task).Owed.Single();
        if (!InFlight(call.Id)) { await UnstaffedAsync(task); return; }
        await writes.RetryAsync(() =>
        {
            using var unit = Handle.BeginUnit();
            unit.Withdraw(call.Key);
            return unit.CommitAsync();
        });
    }

    Message StartRequest(BoardItem task, Call call)
    {
        var copy = Job(task).Copy!;
        var attrs = Attrs.None.With("role", task.Role).With("folder", task.InPlace ? task.Folder : copy.Path).With("lease", copy.Id);
        if (task.Workspace is not null) attrs = attrs.With("workspace", task.Workspace);
        if (task.Room is not null) attrs = attrs.With("room", task.Room);
        if (task.Companion is not null) attrs = attrs.With("companion", task.Companion);
        if (call.Lessons is { } lessons) attrs = attrs.With("lessons", lessons);
        if (call.Sources is { } sources) attrs = attrs.With("sources", sources);
        if (call.Files is { } files) attrs = attrs.With(FilesAttr, files);
        if (task.Plain) return new(Start, task.Id) { Re = task.Claim, Body = call.Text + "\n\n" + Owes(task), Attrs = attrs };
        attrs = attrs.With("repository", task.Repository);
        if (task.Retrospective is not null)
            attrs = attrs.With("readOnly", "true").With("readerDoors", Value.List([Records.RecordService.Name, "status"]));
        var brief = call.Text + "\n\n" + Delivery.Submission.Dependencies(task.Coverage, task.Affected)
            + (task.Retrospective is not null ? "" : "\n\n" + Owes(task));
        return new(Start, task.Id) { Re = task.Claim, Body = brief, Attrs = attrs };
    }

    async Task StartedAsync(BoardItem task, string holder)
    {
        var change = new Message(Claimed, task.Id) { Re = task.Claim, Body = holder };
        if (claims.Remove(task.Id, out var claim))
        {
            claim.Stop();
            await AnswerAsync(claim.Read, task.Id, change);
        }
        else await RecordAsync(change);
        await SettleAsync(task.Id);
    }

    async Task UnstaffedAsync(BoardItem task, string? refused = null)
    {
        await CommitAsync(team.Unstarted(task));
        if (claims.Remove(task.Id, out var claim))
        {
            claim.Stop();
            await RefuseAsync(claim.Read, refused ?? "The claim was stopped.");
        }
    }
}
