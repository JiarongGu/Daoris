using System.Collections.Immutable;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // A session can even close before Work records the accepted start. The root
    // determines the outcome. Descendants only delay access to the folder.
    sealed class Family(string root)
    {
        internal readonly string Root = root;
        internal Hands? Writer;
        internal string? Task;
        internal long? Deferred;
        internal SessionFact.Closed? Close;
        internal bool ReviseOnce;
        internal Retrospective? Review;
        internal long? End;
    }

    readonly Dictionary<string, Family> families = [];
    readonly Dictionary<string, Family> writers = [];
    readonly Dictionary<string, (Family Family, long End)> history = [];
    long historyThrough;

    Family Root(string id) => families.TryGetValue(id, out var family) ? family : families[id] = new(id);

    // A conversation the person opened directly: it has no task, so its place, its role and whether it can take words now are kept here, for a
    // lesson recorded from it and for the work it hands out. What the person said and gave in it is the board's (Board.HeardIn).
    sealed record Conversation(string Session, Configuration.Place Place, string Role, string? Companion)
    {
        /// <summary>The folder of the person's it was opened in, or none where Daoris made it one.</summary>
        internal string? Folder { get; init; }
        internal SessionState State { get; set; }
        internal bool Over => State is SessionState.Done or SessionState.Failed;
        /// <summary>Stopped, it takes nothing until someone resumes it.</summary>
        internal bool Resting => State is SessionState.Stopping or SessionState.Stopped;
    }

    /// <summary>The person's own words in a conversation, or in a text they gave with them.</summary>
    bool PersonSaid(string conversation, string text) => board.HeardIn(conversation).Notes.Any(n => n.Text.Contains(text, StringComparison.Ordinal)
        || n.Materials?.Any(m => m.Text.Contains(text, StringComparison.Ordinal)) == true);

    readonly Dictionary<string, Conversation> conversations = [];

    void Converse(SessionFact fact)
    {
        if (fact is SessionFact.Requested { Parent: null, Lease: null } start) conversations[start.Session] = new(start.Session, start.Place, start.Role, start.Companion) { Folder = start.Own ? null : start.Folder };
        else if (!conversations.TryGetValue(fact.Session, out var conversation)) return;
        else if (fact is SessionFact.Became next) conversation.State = next.State;
        else if (fact is SessionFact.Closed close) conversation.State = close.Failed is null ? SessionState.Done : SessionState.Failed;
    }

    // The conversation a session speaks for: its own, or the one it helps. One that holds a task speaks for that task.
    Conversation? Speaking(string? session) => session is not null && board.RootOf(session) is var root && !families.ContainsKey(root)
        ? conversations.GetValueOrDefault(root) : null;

    BoardItem Lead(Conversation conversation) => board.Talking(conversation.Session, conversation.Place, conversation.Role);

    // What came back while a conversation was stopped is given to it as soon as it goes on. One that is over takes nothing more.
    IEnumerable<string> Waking(SessionFact fact) => fact is SessionFact.Closed or SessionFact.Became { State: not (SessionState.Stopping or SessionState.Stopped) }
        && Speaking(fact.Session) is { } conversation && conversation.Session == fact.Session
        ? board.HandedOutBy(fact.Session).Where(part => Job(part).Owed.Any(c => c.Session is not null)).Select(part => part.Id).ToArray() : [];

    // It may have been given the same words before Daoris last stopped, so the answer on record is taken where there is one.
    async Task HandBackAsync(string part)
    {
        foreach (var call in Job(board[part]).Owed.Where(c => c.Session is not null)) await DispatchAsync(part, call.Id, replay: true);
    }

    void Fold(Stored row, bool replay)
    {
        var change = row.Message;
        var before = team.Job(change.Subject);
        // A lesson changes no task.
        if (team.Take(row).Task is not { } task || change.Kind == Runtime.Protocol.RuntimeProtocol.Learned) return;
        if (change.Kind == Delivery.DeliveryProtocol.Cancelled)
            foreach (var reader in readings.Values.Where(r => r.Claim == change.Re)) reader.Stop.Cancel();
        // A new claim on plain work, and the person's word that a draft is the result, retire its reading.
        if (change.Kind == Staffing || change.Kind == Noted && task.Notes[0].Action == Accepting)
            foreach (var reader in readings.Values.Where(r => r.Task.Id == change.Subject)) reader.Stop.Cancel();
        if (replay) Track(before, Job(task), row.From);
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

    string? Observe(SessionFact fact, string owner, long pos)
    {
        Converse(fact);
        if (fact is SessionFact.Requested request)
        {
            if (request is { Parent: null, Lease: { } lease })
            {
                var root = Root(request.Session);
                root.Writer = new(request.Role, request.Companion);
                leases[request.Session] = lease;
                // A fast turn can be on record ahead of task.claimed.
                if (board.All.FirstOrDefault(t => t.Status == "staffing" && Job(t).Copy?.Id == lease)?.Retrospective is { } source)
                    root.Review = new(source);
            }
            return null;
        }
        if (!families.TryGetValue(owner, out var family)) return null;
        if (family.Root == fact.Session)
        {
            if (fact is SessionFact.Opened opened) family.ReviseOnce = opened.ReviseOnce;
            if (family.End is not null || fact is not (SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped })) return null;
            family.Close = fact as SessionFact.Closed;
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

    // A writer that ended, a check that decided, the last helper gone, a result for an act begun before the writer at work, or a correction of what it, a check
    // or a conversation goes by: the team says what follows.
    async Task SettleAsync(string id)
    {
        if (writers.TryGetValue(id, out var family))
        {
            if (family.End is null)
            {
                if (team.Resulted(board[id]) is { Length: > 0 } news) await CommitAsync(news);
                return;
            }
            if (board[id] is { } held && held.Holder == family.Root)
                await CommitAsync(team.Ended(held, new(family.Root, family.Close, family.ReviseOnce, family.Review)));
            if (board[id].Settling) return;
            families.Remove(family.Root);
            writers.Remove(id);
        }
        if (team.Decided(board[id], InFlight) is { Length: > 0 } next) await CommitAsync(next);
        // The watch dispatches a new proof or return. If it passed while
        // helpers were writing, the last helper's close releases it here.
        else if (family?.Deferred is { } attempt) await DispatchAsync(id, attempt);
    }
}
