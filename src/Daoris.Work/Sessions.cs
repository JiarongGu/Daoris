using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // A session can even close before Work records the accepted start. The root
    // determines the outcome. Descendants only delay access to the folder.
    sealed class Family(string root)
    {
        internal readonly string Root = root;
        internal string? Task;
        internal long? Deferred;
        internal SessionFact.Closed? Close;
        internal bool ReviseOnce;
        internal Retrospective? Review;
        internal long? End;
        internal long OfferedReplies;
        // An offer keeps its identity across retries. Each receipt settles only its own entry.
        internal readonly Dictionary<long, int?> Pending = [];
    }

    readonly Dictionary<string, Family> families = [];
    readonly Dictionary<string, Family> writers = [];
    readonly Dictionary<string, (Family Family, long End)> history = [];
    long historyThrough;

    Family Root(string id) => families.TryGetValue(id, out var family) ? family : families[id] = new(id);

    void Fold(Message change, long version)
    {
        var transition = Board.Watched.Contains(change.Kind);
        var task = transition ? board.Fold(change, version) : board[change.Subject];
        if (change.Kind == Delivery.DeliveryService.Cancelled)
            foreach (var reader in readings.Values.Where(r => r.Claim == change.Re)) reader.Stop.Cancel();
        // A new claim on plain work retires the reading of the old draft.
        if (change.Kind == Staffing)
            foreach (var reader in readings.Values.Where(r => r.Task.Id == change.Subject)) reader.Stop.Cancel();
        if (transition && task.Version != version) return;
        dispatch[task.Id] = change.Kind == Opened ? new() : dispatch[task.Id].After(task, change, version, board);
        // Words the holder must read before its turn can count: the replies to the parts it handed out, and any change of plain
        // work or of a part, whose submission otherwise goes on to its project unread.
        if (change.Kind == Offered && (task.Plain || task.Part || change.Re is not null) && change.Body == task.Holder && change.Text is not null)
        {
            var holder = Root(change.Body);
            holder.Pending.Add(version, null);
            if (change.Re is { } batch) holder.OfferedReplies = batch;
        }
        if (change.Kind == Claimed)
        {
            // Replay can span several writers before recovery settles the last one.
            if (writers.TryGetValue(task.Id, out var prior)) families.Remove(prior.Root);
            var family = Root(task.Holder!);
            family.Task = task.Id;
            if (task.Retrospective is { } source) family.Review ??= new(source);
            writers[task.Id] = family;
        }
    }

    string? Observe(SessionFact fact, long pos, long version)
    {
        var owner = board.RootOf(fact.Session);
        board.Observe(fact, version);
        if (fact is SessionFact.Requested request)
        {
            if (request is { Parent: null, Lease: { } lease })
            {
                var root = Root(request.Session);
                leases[request.Session] = lease;
                // A fast turn can be on record ahead of task.claimed.
                if (board.All.FirstOrDefault(t => t.Status == "staffing" && dispatch[t.Id].Copy?.Id == lease)?.Retrospective is { } source)
                    root.Review = new(source);
            }
            return null;
        }
        if (!families.TryGetValue(owner, out var family)) return null;
        if (family.Root == fact.Session)
        {
            if (fact is SessionFact.Opened opened) family.ReviseOnce = opened.ReviseOnce;
            // A live steer has a receipt. Queued directions and batches of replies start a turn on that entry.
            if (fact is SessionFact.Entered { Entry: { Kind: Entry.Message, OperationId: { } key } input }
                && family.Task is { } id && input.From == Runtime.Protocol.RuntimeProtocol.ServicePrefix + Member.Name
                && dispatch[id].Owed.Find(c => c.Key == key) is { } offer && family.Pending.ContainsKey(offer.Original))
                family.Pending[offer.Original] = input.N;
            int? received = fact switch
            {
                SessionFact.TurnStarted turn => turn.Input,
                SessionFact.Taken live => live.Entry,
                _ => null,
            };
            if (received is not null)
                foreach (var (sent, entry) in family.Pending)
                    if (entry == received) family.Pending.Remove(sent);
            if (family.End is not null || fact is not (SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped })) return null;
            family.Close = fact as SessionFact.Closed;
            if (family.Review is { } review && fact is SessionFact.Closed { Failed: null } closed)
                review.Proposal = closed.Result;
            family.End = pos;
        }
        else if (fact is not SessionFact.Closed) return null;
        if (inbox.Count > 0) historyThrough = pos;
        if (pos <= historyThrough) history[fact.Session] = (family, pos);
        return family.Task;
    }

    // Replay and a read through a commit can both pass a queued door call
    // naming a writer or helper whose close we have already folded.
    Family? FamilyAt(string session, long pos)
    {
        if (pos > historyThrough) history.Clear();
        var family = families.GetValueOrDefault(board.RootOf(session));
        if (history.TryGetValue(session, out var past) && pos < past.End) family = past.Family;
        return family;
    }

    async Task SettleAsync(string id)
    {
        var task = board.Find(id)!;
        if (writers.TryGetValue(id, out var family))
        {
            if (family.End is null) return;
            // Only the holder's successful hand_back supplies a result.
            if (task.Holder == family.Root)
            {
                if (task.Status == "abandoned") await RecordAsync(new(Returning, id) { Body = task.Status });
                else if (task.Stopping) await RecordAsync(new(Released, id));
                // Reuse the room when a turn closed before reading a change or the last batch of replies.
                else if (family.Pending.Count != 0 || task.Yielding && family.OfferedReplies != task.Handed)
                    await CommitAsync(task is { WaitingFor.IsEmpty: true, Paused: false }
                        ? [new(Released, id), new(Staffing, id) { Re = task.Claim, Text = "woken" }] : [new(Released, id)]);
                else if (family.Close is not { Failed: null } closed)
                {
                    var lost = Lost(family) ? task.Notes.Count(n => n.Text == LostWriter) : -1;
                    if (lost is >= 0 and < LostWriters)
                        await CommitAsync([new(Noted, id) { Body = JsonSerializer.Serialize(new Note("service:work", LostWriter), Wire) },
                            new(Staffing, id) { Re = task.Claim, Text = "resume", Body = family.Root }]);
                    // A part comes back with the reason; another task waits with what was kept for its next writer.
                    else await CommitAsync([new(Released, id)
                    {
                        Text = lost >= 0 ? LostAgain + (task.Plain || task.Part ? "" : Kept)
                            : task.Plain || task.Part ? family.Close?.Failed ?? "The agent stopped before returning a result." : Unsubmitted,
                    }, .. Abandoned(task)]);
                }
                else if (Unready(task, family) is { } why) await CommitAsync([new(Released, id) { Text = why }, .. Abandoned(task)]);
                else if (task.Plain && string.IsNullOrWhiteSpace(closed.Result)) await CommitAsync(
                    [new(Released, id) { Text = "The writer called hand_back without a result, so nothing was read. Staff it again." }, .. Abandoned(task)]);
                // A part's reply goes straight back to the task that handed it out; the whole result is read once, there.
                else if (task.Plain)
                {
                    // Record the grant with this draft. History and the live board must make the same decision.
                    var draft = CheckingTask(task, family.Root) with { Text = closed.Result };
                    if (family.ReviseOnce) draft = draft with { Attrs = draft.Attrs.With("reviseOnce", "true") };
                    await CommitAsync([draft, .. Answered(task)]);
                }
                // A part's summary goes back with what its repository accepted; the branch is what is checked.
                else if (task.Retrospective is null)
                    await RecordAsync(CheckingTask(WithDependencies(task), family.Root) with { Text = task.Part ? closed.Result ?? "" : null });
                else await HandOffAsync(task, family.Review!.Proposal!);
                task = board.Find(id)!;
            }
            if (task.Settling) return;
            families.Remove(family.Root);
            writers.Remove(id);
        }
        if (task.Status == "checking" && task.Delivery is { } decision)
        {
            await RecordAsync(decision switch
            {
                "fix" => new(Staffing, id) { Re = dispatch[id].Verdict, Text = "fix" },
                "revise" => new(Staffing, id) { Re = task.Claim, Text = "revise" },
                "redirected" => new(Staffing, id) { Re = dispatch[id].Verdict, Text = "redirect" },
                "landed" when task.Landings.FirstOrDefault()?.State == "landed" => new(Returning, id) { Body = "done" },
                "readyToLand" or "person" => new(Changed, id) { Body = decision },
                "done" when task.Plain => new(Returning, id) { Body = "done" },
                // A paused part keeps its checkout for its resume; a stopped one comes back to its lead.
                "stopped" when task.Part => task.Paused ? new(Released, id) : new(Returning, id) { Body = "abandoned" },
                "stopped" when task.Plain => new(Returning, id) { Body = "ready" },
                "abandoned" => new(Returning, id) { Body = "abandoned" },
                // When the site cannot check this submission, give the reason back to its lead. Copies keeps the unlanded branch.
                "blocked" or "stale" when task.Part => new(Returning, id) { Body = "abandoned" },
                _ => new(Released, id),
            });
        }
        // A part stopped with no session at work (released, never started, yielded, or waiting on the person) comes back to its lead,
        // giving back any room or checkout it had. Settle it here, including on replay.
        else if (task is { Part: true, Stopping: true, Paused: false, Holder: null, Settling: false }
            && task.Status is "ready" or "waiting" or "readyToLand" or "person")
            await CommitAsync(Abandoned(task));
        // A stopped plain task gives its room back; a resume takes a new one.
        else if (task is { Plain: true, Part: false, Delivery: "stopped", Status: "ready" } && dispatch[id].Copy is not null)
            await RecordAsync(new(Returning, id) { Body = "ready" });
        // The watch dispatches a new proof or return. If it passed while
        // helpers were writing, the last helper's close releases it here.
        else if (family?.Deferred is { } attempt) await DispatchAsync(id, attempt);
    }

    // A part that cannot answer is not left for the person to restart: it comes back to the task that handed it out, giving its
    // room back when it took one.
    Message[] Abandoned(BoardItem task) => !task.Part ? []
        : [new(dispatch[task.Id].Copy is null ? Changed : Returning, task.Id) { Body = "abandoned" }];
    static Message[] Answered(BoardItem task) => task.Part ? [new(Returning, task.Id) { Body = "done" }] : [];

    // Runtime ends a leased session that was running when Daoris stopped. Its close is the proof that writer is gone, so the
    // next writer starts by itself in the same room or checkout, with the same request and what the last one left there, a
    // bounded number of times: each restart is on the task, and a further loss waits for the person saying where the work is.
    // A stop or pause the person gave first still holds (the task is stopping), and a project's submission is checked as ever.
    const string LostWriter = "The writer was lost when Daoris restarted. It starts again with the same request.";
    const string LostAgain = "The writer was lost when Daoris restarted again, so it was not started another time.";
    const int LostWriters = 2;
    // Only Runtime's own end of the lease at restart is a loss; a writer that failed before Daoris stopped keeps its failure.
    static bool Lost(Family family) => family.Close?.Failed == Runtime.Protocol.RuntimeProtocol.LeaseEnded;

    const string Kept = " Any commits stay in the task's checkout. Staff the task again to submit them.";
    const string Unsubmitted = "The writer's session ended without calling hand_back, so nothing was submitted." + Kept;

    // What a hand_back cannot submit yet. Each reason stays on the task.
    string? Unready(BoardItem task, Family family) =>
        task.Children.Any(child => !board[child].Settled)
            ? "The writer called hand_back before every child settled, so nothing was submitted. "
              + "Its commits stay in the task's checkout. Staff the task again once the children settle."
        : !task.WaitingFor.IsEmpty
            ? "The writer called hand_back while the task was still waiting, so nothing was submitted. "
              + "Its commits stay in the task's checkout. Staff the task again once the wait clears."
        : task.Retrospective is null ? null
        : family.Review is not { ReadAt: not null }
            ? "The retrospective called hand_back before reading its source through record, so nothing was handed off. Staff it again."
        : string.IsNullOrWhiteSpace(family.Review.Proposal)
            ? "The retrospective called hand_back without a proposal, so nothing was handed off. Report abandoned when there is no change."
        : null;

    static Message CheckingTask(BoardItem task, string builder) => new(Checking, task.Id)
    {
        Re = task.Claim, Body = builder,
        Attrs = Attrs.None.With("affected", Value.List(task.Affected)).With("coverage", JsonSerializer.Serialize(task.Coverage, Wire)),
    };
}
