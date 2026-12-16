using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // Staffing reserves one task. Only rejoin a request sent by that attempt's
    // Work consumer, even if a new kernel replaced it.
    sealed class Attempt(BoardItem before, long? sender, long seq)
    {
        internal readonly BoardItem Before = before;
        internal Message? Request;
        internal bool Sent(Stored row) => row.From == sender && (row.Message.Kind == Start
            ? row.Message.Subject == Before.Id && row.Message.Re == seq
            : row.Message.Subject == AttemptName(Before, seq));
    }

    static string AttemptName(BoardItem task, long seq) => FormattableString.Invariant($"{task.Id}-{seq}");

    abstract record CopyFact;
    sealed record Taken(BoardItem Before, Read? Claim, CopyLease? Copy, DateTimeOffset By, string? Error = null) : CopyFact;
    sealed record Retry(BoardItem Task) : CopyFact;

    // Only the reader records and folds a handoff. Even a cancelled claim can
    // receive a committed copy, in which case the task owes its return.
    async Task<CopyFact> TakeAsync(BoardItem task, string attempt, Read? claim)
    {
        var span = claim is null ? writes.Lease : writes.Lease * 0.9;
        var by = writes.Clock.GetUtcNow() + span;
        if (task.Copy is { } retained) return new Taken(task, claim, retained, by);
        using var bound = new CancellationTokenSource(span, writes.Clock);
        using var taking = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, claim?.Ended ?? default, stopping.Token);
        var client = new CopyClient(Handle);
        var ask = new CopyRequest(task.Folder, attempt, task.Branch);
        try
        {
            var copy = await writes.RetryAsync(() => client.TakeAsync(ask, attempt, writes.Deadline, taking.Token), taking.Token);
            return new Taken(task, claim, copy, by);
        }
        catch (Exception error) when (error is CopyRefusedException or JsonException or OperationCanceledException)
        {
            return new Taken(task, claim, null, by, error.Message);
        }
    }

    async Task<string> StartAsync(Message request, CancellationToken until)
    {
        var answer = await writes.RetryAsync(() => Handle.CallAsync(request, cancel: until), until);
        using var attachment = answer.Attachment;
        if (answer.Reply?.Message is not { Kind: Started } reply)
            throw new Refusal(answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "The session could not start.");
        return reply.Subject;
    }

    async Task RecoverAsync(Attempt attempt)
    {
        var task = attempt.Before;
        if (attempt.Request is { Kind: CopiesService.Take } take && board.Find(task.Id)!.Copy is null)
        {
            pending.Add(TakeAsync(task, take.Subject, null));
            return;
        }
        try
        {
            if (attempt.Request is { Kind: Start } request)
            {
                using var bound = new CancellationTokenSource(writes.Lease, writes.Clock);
                var holder = await StartAsync(request, bound.Token);
                await RecordAsync(new(Claimed, task.Id) { Re = request.Re, Body = holder });
                return;
            }
        }
        catch (Exception error) when (error is Refusal or OperationCanceledException) { }
        await UnstaffedAsync(task);
    }

    async Task FinishAsync(Taken taken)
    {
        var task = taken.Before;
        if (task.Copy is null && taken.Copy is { } received)
            await RecordAsync(new(Copied, task.Id) { Body = JsonSerializer.Serialize(received, Wire) });
        if (taken.Claim is not { } read)
        {
            await UnstaffedAsync(task);
            await SettleAsync(task.Id);
            return;
        }
        var seq = read.Message.Seq;
        string holder;
        try
        {
            var copy = taken.Copy ?? throw new Refusal(taken.Error!);
            var current = board[task.Id];
            if (current.StartCancelled) throw new Refusal("The person stopped this claim.");
            var left = taken.By - writes.Clock.GetUtcNow();
            if (left <= TimeSpan.Zero) throw new Refusal("The claim expired.");
            using var bound = new CancellationTokenSource(left, writes.Clock);
            using var taking = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, read.Ended);
            taking.Token.ThrowIfCancellationRequested();
            var attrs = Attrs.None.With("role", task.Role).With("folder", copy.Path).With("repository", task.Repository).With("lease", copy.Id);
            if (task.Workspace is not null) attrs = attrs.With("workspace", task.Workspace);
            holder = await StartAsync(new(Start, task.Id)
            {
                Request = true, Deadline = writes.Deadline, Key = $"work/start/{AttemptName(task, seq)}", Re = seq,
                Body = current.StartBrief, Attrs = attrs,
            }, taking.Token);
        }
        catch (Exception error) when (error is Refusal or OperationCanceledException)
        {
            await UnstaffedAsync(task);
            await SettleAsync(task.Id);
            await RefuseAsync(read, error.Message);
            return;
        }
        var change = new Message(Claimed, task.Id) { Body = holder };
        await AnswerAsync(read, board.After(change), change);
    }

    // A refused first start leaves an unused checkout. A later refusal cannot
    // discard the work already made there by another session.
    Task UnstaffedAsync(BoardItem before) => RecordAsync(before.Copy is null && board.Find(before.Id)!.Copy is not null
        ? new(Returning, before.Id) { Body = "ready" } : new(Released, before.Id));

    // An admitted or scheduled send comes back through the inbox. If the send
    // itself fails there is no reply to wake us, so the reader needs a timer.
    readonly Dictionary<long, string> returns = [];

    async Task<CopyFact> RetryAsync(BoardItem task)
    {
        await Task.Delay(writes.Backoff, writes.Clock, stopping.Token);
        return new Retry(task);
    }

    async Task ReturnAsync(BoardItem task, bool retry = false)
    {
        var request = CopyClient.ReturnRequest(task.Copy!.Id, writes.Deadline);
        if (retry) request = request with { Due = writes.Clock.GetUtcNow() + writes.Backoff };
        Sent? sent;
        try { sent = await Handle.SendAsync(request); }
        catch (Exception) { sent = null; }
        if (sent is { Verdict: Verdict.Admitted or Verdict.Scheduled }) returns.Add(sent.Seq, task.Id);
        else pending.Add(RetryAsync(task));
    }

    async Task NoticeAsync(Read read)
    {
        var reply = read.Message.Message;
        var fromCopies = read.Sender is { } sender && RuntimeService.From(sender) == ServicePrefix + CopiesService.Member.Name;
        if ((fromCopies || read.Message.From is null) && reply.Re is { } seq && returns.Remove(seq, out var id))
        {
            var task = board.Find(id)!;
            if (fromCopies && reply.Kind == CopiesService.Done && reply.Subject == task.Copy!.Id)
                await RecordAsync(new(Returned, id) { Re = seq });
            else await ReturnAsync(task, retry: true);
        }
        await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt));
    }
}
