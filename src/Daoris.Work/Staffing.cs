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

    public const string Submission = "To submit, commit in this checkout, then call hand_back with a short summary. "
        + "hand_back ends this session and submits the branch for checks. Nothing is submitted until you call it.";

    public const string PlainSubmission = "When the result is ready, call hand_back with the result itself as its text. "
        + "If the work needs something only the person can give and the request, its materials and this room do not hold it, "
        + "ask for it here and end your turn: the answer comes back to you in this session. Do not hand back an account of what is "
        + "missing in place of the result, unless the request asks for one. "
        + "Another agent, of another maker when one is ready, reads it against the request before it reaches the person. "
        + "Send nothing outside this room.";

    public const string PartSubmission = "When your answer is ready, call hand_back with the answer itself as its text, and say what it rests on. "
        + "It goes back to whoever handed you this part. Send nothing outside this room.";

    /// <summary>What a part in a repository owes after its submission: the change goes through this repository's own checks and landing.</summary>
    public const string PartLanding = "Your summary goes back to whoever handed you this part once this repository has checked and landed the change.";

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
        var call = dispatch[task.Id].Owed.Single();
        if (!InFlight(call)) { await UnstaffedAsync(task); return; }
        await writes.RetryAsync(() =>
        {
            using var unit = Handle.BeginUnit();
            unit.Withdraw(call.Key);
            return unit.CommitAsync();
        });
    }

    Message StartRequest(BoardItem task, Call call)
    {
        var copy = dispatch[task.Id].Copy!;
        var attrs = Attrs.None.With("role", task.Role).With("folder", copy.Path).With("lease", copy.Id);
        if (task.Workspace is not null) attrs = attrs.With("workspace", task.Workspace);
        if (dispatch[task.Id].Previous is { Length: > 0 } previous) attrs = attrs.With("previous", previous);
        if (call.Lessons is { } lessons) attrs = attrs.With("lessons", lessons);
        if (task.Plain) return new(Start, task.Id) { Re = task.Claim, Body = call.Text + "\n\n" + (task.Part ? PartSubmission : PlainSubmission), Attrs = attrs };
        attrs = attrs.With("repository", task.Repository);
        if (task.Retrospective is not null)
            attrs = attrs.With("readOnly", "true").With("readerDoors", Value.List([Records.RecordService.Name, "status"]));
        var brief = call.Text + "\n\n" + Delivery.Submission.Dependencies(task.Coverage, task.Affected)
            + (task.Retrospective is not null ? "" : "\n\n" + Submission + (task.Part ? " " + PartLanding : ""));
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
    async Task UnstaffedAsync(BoardItem task, string why = "The claim was stopped.")
    {
        // A part that never started comes back to the task that handed it out, as one that failed does, giving back what it took.
        // Plain work's room is its task's alone: a withdrawn start ends it as a stop does and gives the room back.
        if (task.Part && task.Paused) await RecordAsync(new(Released, task.Id));
        else if (task.Part) await CommitAsync([new(Released, task.Id), .. Abandoned(task)]);
        else if (task.Plain && dispatch[task.Id].Copy is not null)
            await CommitAsync([new(Released, task.Id), new(Returning, task.Id) { Body = "ready" }]);
        else await RecordAsync(dispatch[task.Id] is { Fresh: true, Copy: not null }
            ? new(Returning, task.Id) { Body = "ready" } : new(Released, task.Id));
        if (claims.Remove(task.Id, out var claim))
        {
            claim.Stop();
            await RefuseAsync(claim.Read, why);
        }
    }
}
