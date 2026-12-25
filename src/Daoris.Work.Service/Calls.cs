using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;
using Call = Daoris.Work.Team.Call;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // A keyed send puts the outcome in the same ordered inbox as stops.
    // Only a rejoin needs a waiter, to collect an answer already on record.
    sealed record Outcome(string Task, long Id, Message? Reply, string? Error = null, long? Rejoined = null);
    readonly List<Task> pending = [];
    readonly Dictionary<long, (string Task, Call Call)> active = [];
    bool InFlight(long call) => active.Values.Any(a => a.Call.Id == call);
    Dispatch Job(BoardItem task) => team.Job(task.Id)!;

    Message Request(BoardItem task, Call call)
    {
        // An untaken staffing request expires with room left on its claim.
        var by = call.Staffing ? writes.Clock.GetUtcNow() + writes.Lease / 2 : writes.Deadline;
        var job = Job(task);
        var request = call.Kind switch
        {
            // Plain work takes an empty room, also when its writer works in a folder of the person's: the room holds the lease and nothing is copied.
            CopiesService.Take => CopyClient.TakeRequest(new(task.Plain ? "" : task.Folder, Checkout(task), team.From(task), Detached: task.Retrospective is not null && !task.Plain), by),
            CopiesService.Return => CopyClient.ReturnRequest(job.Copy!.Id, by),
            CopiesService.Init => CopyClient.InitRequest(task.Workspace!, task.Repository, FirstDeclaration, by),
            // Registered as a new file only: an empty hash replaces nothing, so a file already there is never overwritten.
            ConfigurationService.Write => new Message(call.Kind, task.Id)
            {
                Attrs = Attrs.None.With("scope", $"repositories/{task.Repository}").With("replaces", ""),
                Body = JsonSerializer.Serialize(new { version = 1, repositoryFolder = call.Text, workspace = task.Workspace }),
            },
            DeliveryService.Prove => new Message(call.Kind, task.Id) { Re = task.Claim, Body = JsonSerializer.Serialize(Proof(task, job), Wire) },
            Start => StartRequest(team.WithDependencies(task), call),
            Say => new Message(Say, call.Session!) { Body = call.Text!, Attrs = Manner(call) },
            _ => new Message(call.Kind, call.Session!),
        };
        return request with { Request = true, Key = call.Key, Deadline = by };
    }

    // A project's reader judges by the request its writer had, with where each part came from, and by nothing its writers kept.
    Submission Proof(BoardItem task, Dispatch job)
    {
        var request = Grounds.Request(task);
        return new(task.Repository, task.Folder, job.Copy!.Branch!, task.Branch, job.Builder!, job.Copy.Id, request.Text,
            task.Affected, task.Coverage, task.Expected)
            {
                Sources = request.Sources, Asked = task.Asked,
                Authors = [.. board.Line(task).SelectMany(part => Job(part).Writers).Distinct()],
                Named = [.. task.Draft?.Files?.Select(f => f.Name) ?? []],
            };
    }

    // When a session takes the words up, whose they are and the files that go with them.
    static Attrs Manner(Call call)
    {
        var attrs = call.Delivery is { } delivery ? Attrs.None.With("delivery", delivery) : Attrs.None;
        if (call.Author is { } author) attrs = attrs.With("author", author);
        return call.Files is { } files ? attrs.With(FilesAttr, files) : attrs;
    }

    bool Cancelled(BoardItem task) => task.LettingGo ||
        !Job(task).Automatic && (!claims.TryGetValue(task.Id, out var claim) || claim.Read.Ended.IsCancellationRequested);

    async Task DispatchAsync(string id, long attempt, bool replay = false)
    {
        var task = board[id];
        if (Job(task).Owed.Find(c => c.Id == attempt) is not { } call || InFlight(call.Id)) return;
        var prior = replay ? attempts.GetValueOrDefault(call.Key).Sent : null;
        // A folder is busy until the last helper closes. Its close sends the deferred return, proof or new start.
        var needsFolder = call.Kind is CopiesService.Return or DeliveryService.Prove || call.Kind == Start && prior is null && task.Settling;
        if (needsFolder && writers.TryGetValue(id, out var family))
        {
            family.Deferred = attempt;
            return;
        }
        if (call.Staffing && prior is null && Cancelled(task))
        {
            await UnstaffedAsync(task);
            return;
        }
        // A name registered since the split is made already where it is this workspace's; another's is not this part's to touch.
        if (call.Kind == CopiesService.Init && map.Repositories.Contains(task.Repository))
        {
            if (Reached(task, null) is { } there)
                await RecordAsync(new(Enrolled, id) { Re = attempt, Body = there.Folder, Text = there.Line });
            else await RetryAsync(task, call, $"{task.Repository} is registered in another workspace, not {task.Workspace}; nothing was made.", refused: true);
            return;
        }
        var conversation = Speaking(call.Session);
        // A stopped conversation is given it when it goes on (Waking).
        if (conversation is { Resting: true }) return;
        if (call.Session is { } session && (conversation is not null ? conversation.Over
            : !families.TryGetValue(board.RootOf(session), out var recipient) || recipient.Root == session && recipient.End is not null))
        {
            await RecordAsync(new(Cleared, id) { Re = attempt, Body = "closed" });
            return;
        }

        var request = prior ?? Request(task, call);
        Sent sent;
        Task<Answer>? answer = null;
        try
        {
            if (replay)
            {
                // A resend can have an answer already recorded, even under
                // an earlier consumer. Await admission alone in either case.
                using var unit = Handle.BeginUnit();
                answer = unit.Call(request).Answer;
                sent = (await unit.CommitAsync())[0];
            }
            else sent = await Handle.SendAsync(request);
        }
        catch (Exception error) when (error is not ObjectDisposedException)
        {
            await RetryAsync(task, call, error.Message);
            return;
        }
        if (sent.Verdict is Verdict.Denied or Verdict.Unread)
        {
            await FinishAsync(new(id, call.Id, null, sent.Reason ?? sent.Verdict.ToString()));
            return;
        }
        active.Add(sent.Seq, (id, call));
        if (answer is null) return;
        var waiting = RejoinAsync(id, call, answer);
        if (waiting.IsCompleted) await FinishAsync(await waiting);
        else pending.Add(waiting);
    }

    async Task NoticeAsync(Read read)
    {
        var reply = read.Message.Message;
        if (reply.Kind == Due && read.Message.From == Handle.Consumer)
            await DispatchAsync(reply.Subject, reply.Re!.Value);
        else if (reply.Re is { } seq && active.TryGetValue(seq, out var sent) && reply.Kind != Kinds.Released)
        {
            // The kernel's word, or the answer that ended the request. An interceptor may have given it in place of the service asked.
            if (read.Message.From is null || read.IsAnswer)
            {
                active.Remove(seq);
                await FinishAsync(new(sent.Task, sent.Call.Id, reply));
            }
        }
        await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt));
    }

    async Task FinishAsync(Outcome outcome)
    {
        if (outcome.Rejoined is { } seq && !active.Remove(seq)) return;
        var task = board[outcome.Task];
        if (outcome.Id == task.Claim && claims.ContainsKey(task.Id))
        {
            await WithdrawAsync(task);
            return;
        }
        if (Job(task).Owed.Find(c => c.Id == outcome.Id) is not { } call) return;
        var reply = outcome.Reply;
        switch (call.Kind)
        {
            case CopiesService.Take when reply is { Kind: CopiesService.Done } && Handoff(task, reply):
                await RecordAsync(new(Copied, task.Id) { Re = call.Id, Body = reply.Body });
                return;
            case CopiesService.Init when reply is { Kind: CopiesService.Done, Text.Length: > 0 } && reply.Subject == task.Repository:
                await RecordAsync(new(Made, task.Id) { Re = call.Id, Body = reply.Text });
                return;
            // A write can finish before its settings take effect. A replay may find the file already there.
            // Use only the active registration for this folder.
            case ConfigurationService.Write when Reached(task, call.Text!) is { } there:
                await RecordAsync(new(Enrolled, task.Id) { Re = call.Id, Body = there.Folder, Text = there.Line });
                return;
            case Start when reply is { Kind: Started }:
                await StartedAsync(task, reply.Subject);
                return;
            case CopiesService.Return when reply is { Kind: CopiesService.Done } && reply.Subject == Job(task).Copy!.Id:
                await RecordAsync(new(Returned, task.Id) { Re = call.Id });
                return;
            case DeliveryService.Prove when reply is { Kind: DeliveryService.Accepted } && reply.Subject == task.Id:
                await RecordAsync(new(Cleared, task.Id) { Re = call.Id });
                return;
            case DeliveryService.Prove when task.Stopping:
                await RecordAsync(new(Released, task.Id));
                await SettleAsync(task.Id);
                return;
            case Say when reply is { Kind: Queued } && reply.Subject == call.Session:
                await RecordAsync(new(Cleared, task.Id) { Re = call.Id, Body = "queued" });
                return;
            case Stop when reply is { Kind: CarriedOut } && reply.Subject == call.Session:
                await RecordAsync(new(Cleared, task.Id) { Re = call.Id, Body = "stopped" });
                return;
        }
        if (call.Staffing && Cancelled(task))
            await UnstaffedAsync(task);
        else await RetryAsync(task, call, reply?.Text ?? reply?.Kind ?? outcome.Error!, refused: reply?.Kind == Refused,
            copies: call.Kind == CopiesService.Take ? CopyClient.Refusal(reply) : null);
    }

    /// <summary>The first declaration of a repository Work makes: one independent reading, which its desk may change.</summary>
    internal const string FirstDeclaration = """{"checks":[{"name":"review","role":"reader"}],"delivery":{"land":"git:local","autoLand":true}}""";

    // The registration a part asked to make, where one stands already: in its workspace, and at the folder made, or any where none was made yet.
    Repository? Reached(BoardItem task, string? folder) =>
        map.Repositories.Contains(task.Repository) && map.Registration(task.Repository) is var there && there.Workspace == task.Workspace
            && (folder is null || there.At(folder, folders))
            ? there : null;

    // Validate before committing. Work needs the same lease on replay.
    static bool Handoff(BoardItem task, Message reply)
    {
        try
        {
            return reply.Subject == Checkout(task) && JsonSerializer.Deserialize<CopyLease>(reply.Body, Wire)
                is { Id.Length: > 0, Path.Length: > 0 } lease && lease.Task == reply.Subject;
        }
        catch (JsonException) { return false; }
    }

    // Back off even when the send itself fails. A stop removes the obligation,
    // so a late timer cannot recreate a cancelled call.
    async Task RetryAsync(BoardItem task, Call call, string error, bool refused = false, CopyRefusedException? copies = null)
    {
        // Copies names the kind of its refusal and says when so many of a kind settle it. Its words can differ each time, or not at all.
        var alike = call.Again(call.Id, copies?.Code).Alike;
        // The board keeps the reason and the time of the next try until the call is answered.
        var prior = task.FailureOf(call.Id);
        var attrs = Attrs.None.With(WorkProtocol.NextTry, NextTry(prior, alike).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        var retry = new Message(Retrying, task.Id) { Re = call.Id, Text = error, Attrs = copies?.Code is { } code ? attrs.With("code", code) : attrs };
        var again = alike > 0 ? alike > 1 : prior?.Reason == error;
        var automatic = Job(task).Automatic;
        // Work's own staffing tries again once for a reason it has not met; the same reason twice is the person's to answer.
        // A claim the person holds is answered the same way when the service itself refused twice for one reason; a lapse or a
        // failed send is a wait, retried for as long as the claim lasts.
        var settled = alike > 0 ? copies!.Settles(alike) : again && (automatic || refused);
        if (call.Staffing && settled && automatic) await CommitAsync(team.Unstarted(task, $"The agent could not start: {error}"));
        else if (call.Staffing && settled) await UnstaffedAsync(task, $"The agent could not start: {error}");
        else if (call.Staffing && !again)
        {
            await CommitAsync([retry, Noting(task.Id, new(Author, error, Unstaffed))]);
        }
        else if (!call.Retried && call.Session is { } session)
        {
            await CommitAsync([retry, Noting(task.Id, new(Author, $"Retrying {call.Kind} for session {session}. {error}"))]);
        }
        else await RecordAsync(retry);
    }
}
