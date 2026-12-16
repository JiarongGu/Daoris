using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // The taking group serializes attempts. On replay, only rejoin a request actually
    // sent by this attempt's Work consumer, even if a new kernel replaced it.
    sealed class Attempt(BoardItem before, long? sender)
    {
        internal readonly BoardItem Before = before;
        internal readonly long? Sender = sender;
        internal Message? Request;
    }

    async Task<CopyLease> TakeAsync(BoardItem task, string attempt, CancellationToken until)
    {
        var client = new CopyClient(Handle);
        var ask = new CopyRequest(task.Folder, attempt, task.Branch);
        var copy = await writes.RetryAsync(() => client.TakeAsync(ask, attempt, writes.Deadline, until), until);
        await RecordAsync(new(Copied, task.Id) { Body = JsonSerializer.Serialize(copy, Wire) });
        return copy;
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
        using var bound = new CancellationTokenSource(writes.Lease, writes.Clock);
        try
        {
            if (attempt.Request is { Kind: Start } request)
            {
                var holder = await StartAsync(request, bound.Token);
                await RecordAsync(new(Claimed, task.Id) { Re = request.Re, Body = holder });
                return;
            }
            if (attempt.Request is { Kind: CopiesService.Take } take && board.Find(task.Id)!.Copy is null)
                await TakeAsync(task, take.Subject, bound.Token);
        }
        catch (Exception error) when (error is CopyRefusedException or Refusal or OperationCanceledException) { }
        await UnstaffedAsync(task);
    }

    async Task<string> StaffAsync(Read read, BoardItem task)
    {
        var seq = read.Message.Seq;
        var attempt = FormattableString.Invariant($"{task.Id}-{seq}");
        await RecordAsync(new(Staffing, task.Id) { Re = seq });
        using var bound = new CancellationTokenSource(writes.Lease * 0.9, writes.Clock);
        using var taking = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, read.Ended);
        try
        {
            var copy = task.Copy ?? await TakeAsync(task, attempt, taking.Token);
            taking.Token.ThrowIfCancellationRequested();
            var attrs = Attrs.None.With("role", task.Role).With("folder", copy.Path).With("repository", task.Repository).With("lease", copy.Id);
            if (task.Workspace is not null) attrs = attrs.With("workspace", task.Workspace);
            return await StartAsync(new(Start, task.Id)
            {
                Request = true, Deadline = writes.Deadline, Key = $"work/start/{attempt}", Re = seq,
                Body = task.Brief, Attrs = attrs,
            }, taking.Token);
        }
        catch (Exception error) when (error is CopyRefusedException or Refusal or OperationCanceledException)
        {
            await UnstaffedAsync(task);
            await SettleAsync(task.Id);
            throw;
        }
    }

    // A refused first start leaves an unused checkout. A later refusal cannot
    // discard the work already made there by another session.
    Task UnstaffedAsync(BoardItem before) => RecordAsync(before.Copy is null && board.Find(before.Id)!.Copy is not null
        ? new(Returning, before.Id) { Body = "ready" } : new(Released, before.Id));

    // Keep reading the board while Copies works. The task records what to return.
    // These sequences correlate replies for this attachment alone.
    readonly Dictionary<long, string> returns = [];

    async Task ReturnAsync(BoardItem task, bool retry = false)
    {
        var request = CopyClient.ReturnRequest(task.Copy!.Id, writes.Deadline);
        if (retry) request = request with { Due = writes.Clock.GetUtcNow() + writes.Backoff };
        var sent = await writes.RetryAsync(() => Handle.SendAsync(request));
        if (sent.Verdict is Verdict.Admitted or Verdict.Scheduled) returns.Add(sent.Seq, task.Id);
        else if (!retry) await ReturnAsync(task, retry: true);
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
