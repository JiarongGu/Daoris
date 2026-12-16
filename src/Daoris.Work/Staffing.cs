using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // This single reader can be between take and claim on just one task. The last
    // request by this consumer is itself the durable intent. A new kernel has new
    // consumers and Copies is already returning all the previous kernel's leases.
    Message? pending;

    async Task RecoverAsync(Message request)
    {
        using var bound = new CancellationTokenSource(writes.Lease, writes.Clock);
        if (request.Kind == CopiesService.Take)
        {
            var ask = JsonSerializer.Deserialize<CopyRequest>(request.Body, Wire)!;
            CopyLease orphan;
            try { orphan = await new CopyClient(Handle).TakeAsync(ask, ask.Task, writes.Deadline, bound.Token); }
            catch (CopyRefusedException) { return; }
            await ReturnAsync(orphan.Id);
            return;
        }
        var copy = ((Value.Text)request.Attrs["lease"]!).V;
        var answer = await Handle.CallAsync(request, cancel: bound.Token);
        using var attachment = answer.Attachment;
        if (answer.Reply?.Message is { Kind: Started } started)
            await RecordAsync(new(Claimed, request.Subject) { Re = request.Re, Body = JsonSerializer.Serialize(new Claim(started.Subject, copy), Wire) });
        else await ReturnAsync(copy);
    }

    async Task<Claim> StaffAsync(Read read, BoardItem task)
    {
        // Copies retains a branch after return. Each attempt needs a fresh branch even
        // when the previous occupant still has cleanup pending.
        var attempt = FormattableString.Invariant($"{task.Id}-{read.Message.Seq}");
        using var bound = new CancellationTokenSource(writes.Lease * 0.9, writes.Clock);
        using var taking = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, read.Ended);
        var copy = await new CopyClient(Handle).TakeAsync(new(task.Folder, attempt, task.Branch), attempt, writes.Deadline, taking.Token);
        var started = false;
        try
        {
            taking.Token.ThrowIfCancellationRequested();
            var attrs = Attrs.None.With("role", task.Role).With("folder", copy.Path).With("repository", task.Repository).With("lease", copy.Id);
            if (task.Workspace is not null) attrs = attrs.With("workspace", task.Workspace);
            var request = new Message(Start, task.Id)
            {
                Request = true, Deadline = writes.Deadline, Key = $"work/start/{attempt}", Re = read.Message.Seq,
                Body = task.Brief, Attrs = attrs,
            };
            var answer = await writes.RetryAsync(() => Handle.CallAsync(request, cancel: taking.Token), taking.Token);
            using var attachment = answer.Attachment;
            if (answer.Reply?.Message is not { Kind: Started } reply)
                throw new Refusal(answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "The session could not start.");
            started = true;
            return new(reply.Subject, copy.Id);
        }
        finally
        {
            if (!started) await ReturnAsync(copy.Id);
        }
    }

    async Task ReturnAsync(string copy, string? task = null)
    {
        using var bound = new CancellationTokenSource(writes.Lease, writes.Clock);
        var client = new CopyClient(Handle);
        try { await writes.RetryAsync(() => client.ReturnAsync(copy, writes.Deadline, bound.Token), bound.Token); }
        catch (Exception error) when (error is CopyRefusedException or OperationCanceledException)
        {
            // A missing answer leaves the return owed. A detached handle stops here,
            // and replay picks up the closed family. A live one retries off the request path.
            var retry = new Message(Retry, copy) { Body = task ?? "", About = Handle.Consumer, Due = writes.Clock.GetUtcNow() + writes.Backoff };
            var sent = await writes.RetryAsync(() => Handle.SendAsync(retry));
            if (sent.Verdict is not (Verdict.Scheduled or Verdict.Admitted)) throw;
            return;
        }
        if (task is not null && board.Find(task) is { Occupant: { } occupant } item && occupant.Copy == copy)
        {
            var success = families[occupant.Holder].Successful && item.Status == "done";
            await RecordAsync(new(Released, task) { Body = success ? "done" : "ready" });
        }
    }

    // A close may precede the claim fact (even the start reply can still be in flight).
    // Keep the root's outcome until its last helper, including nested helpers, settles.
    sealed class Family(string root)
    {
        internal readonly string Root = root;
        internal string? Task;
        internal int Writers = 1;
        internal bool Successful;
        internal bool Ended;
    }

    readonly Dictionary<string, Family> families = [];

    Family Root(string id) => families.TryGetValue(id, out var family) ? family : families[id] = new(id);

    void Fold(Message change, long version)
    {
        if (change.Kind == Released) families.Remove(board.Find(change.Subject)!.Holder!);
        var task = board.Fold(change, version);
        if (change.Kind == Claimed)
        {
            pending = null;
            Root(task.Holder!).Task = task.Id;
        }
    }

    Family? Observe(SessionFact fact)
    {
        if (fact is SessionFact.Requested request)
        {
            if (request.Parent is { } parent && families.TryGetValue(parent.Session, out var tree))
            {
                families.Add(request.Session, tree);
                tree.Writers++;
            }
            else if (request.Lease is not null) Root(request.Session);
            return null;
        }
        if (!families.TryGetValue(fact.Session, out var family)) return null;
        if (family.Root == fact.Session)
        {
            if (family.Ended || fact is not (SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped })) return null;
            family.Successful = fact is SessionFact.Closed { Failed: null };
            family.Ended = true;
        }
        else if (fact is SessionFact.Closed) families.Remove(fact.Session);
        else return null;
        family.Writers--;
        return family;
    }

    Task SettleAsync(Family family) => family.Writers == 0 && family.Task is { } id
        ? ReturnAsync(board.Find(id)!.Occupant!.Copy, id) : Task.CompletedTask;
}
