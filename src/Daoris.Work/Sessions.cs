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
        internal int Writers = 1;
        internal long? Deferred;
        internal bool Successful;
        internal Retrospective? Review;
        internal long? End;
    }

    readonly Dictionary<string, Family> families = [];
    readonly Dictionary<string, Family> writers = [];
    readonly Dictionary<string, (Family Family, long End)> history = [];
    long replayThrough;

    Family Root(string id) => families.TryGetValue(id, out var family) ? family : families[id] = new(id);

    void Fold(Message change, long version)
    {
        var transition = Board.Watched.Contains(change.Kind);
        var task = transition ? board.Fold(change, version) : board[change.Subject];
        if (change.Kind == Delivery.DeliveryService.Cancelled)
            foreach (var reader in readings.Values.Where(r => r.Claim == change.Re)) reader.Stop.Cancel();
        if (transition && task.Version != version) return;
        dispatch[task.Id] = change.Kind == Opened ? new() : dispatch[task.Id].After(task, change, version);
        if (change.Kind == Claimed)
        {
            var family = Root(task.Holder!);
            family.Task = task.Id;
            if (task.Retrospective is { } source) family.Review ??= new(source);
            writers[task.Id] = family;
        }
    }

    string? Observe(SessionFact fact, long pos)
    {
        if (fact is SessionFact.Requested request)
        {
            if (request.Parent is { } parent && families.TryGetValue(parent.Session, out var tree))
            {
                families.Add(request.Session, tree);
                tree.Writers++;
            }
            else if (request.Lease is { } lease)
            {
                var root = Root(request.Session);
                // A fast turn can be on record ahead of task.claimed.
                if (board.All.FirstOrDefault(t => t.Status == "staffing" && dispatch[t.Id].Copy?.Id == lease)?.Retrospective is { } source)
                    root.Review = new(source);
            }
            return null;
        }
        if (!families.TryGetValue(fact.Session, out var family)) return null;
        if (family.Root == fact.Session)
        {
            if (family.End is not null || fact is not (SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped })) return null;
            family.Successful = fact is SessionFact.Closed { Failed: null };
            if (family.Review is { } review && fact is SessionFact.Closed { Failed: null } closed)
                review.Proposal = closed.Result;
            family.End = pos;
        }
        else if (fact is not SessionFact.Closed) return null;
        family.Writers--;
        if (pos <= replayThrough) history[fact.Session] = (family, pos);
        if (family.Task is not null || fact.Session != family.Root) families.Remove(fact.Session);
        return family.Task;
    }

    // The first live request past replay has passed all the queued door calls.
    // Earlier calls may still name a writer or helper whose close we have folded.
    Family? FamilyAt(string session, long pos)
    {
        if (pos > replayThrough) history.Clear();
        var family = families.GetValueOrDefault(session);
        if (history.TryGetValue(session, out var past) && pos < past.End) family = past.Family;
        return family;
    }

    async Task SettleAsync(string id)
    {
        var task = board.Find(id)!;
        if (writers.TryGetValue(id, out var family))
        {
            if (family.End is null) return;
            families.Remove(family.Root);
            if (task.Holder == family.Root)
            {
                if (task.Retrospective is not null && task.Status == "done" && !task.Stopping &&
                    family.Review is { ReadAt: not null, Proposal: { } proposal } && !string.IsNullOrWhiteSpace(proposal))
                    await HandOffAsync(task, proposal);
                else await RecordAsync(task.Status switch
                {
                    "abandoned" => new(Returning, id) { Body = task.Status },
                    "done" when task.Retrospective is null && family.Successful && !task.Stopping =>
                        CheckingTask(WithDependencies(task), family.Root),
                    _ => new(Released, id),
                });
                task = board.Find(id)!;
            }
            if (family.Writers != 0) return;
            writers.Remove(id);
        }
        if (task.Status == "checking" && task.Delivery is { } decision)
        {
            await RecordAsync(decision switch
            {
                "fix" => new(Staffing, id) { Re = dispatch[id].Verdict, Text = "fix" },
                "landed" when task.Landings.FirstOrDefault()?.State == "landed" => new(Returning, id) { Body = "done" },
                "readyToLand" or "person" => new(Changed, id) { Body = decision },
                "abandoned" => new(Returning, id) { Body = "abandoned" },
                _ => new(Released, id),
            });
        }
        // The watch dispatches a new proof or return. If it passed while
        // helpers were writing, the last helper's close releases it here.
        else if (family?.Deferred is { } attempt) await DispatchAsync(id, attempt);
    }

    static Message CheckingTask(BoardItem task, string builder) => new(Checking, task.Id)
    {
        Re = task.Claim, Body = builder,
        Attrs = Attrs.None.With("affected", Value.List(task.Affected)).With("coverage", task.Coverage),
    };
}
