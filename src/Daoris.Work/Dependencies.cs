using System.Text.Json;
using Daoris.Kernel;
using Daoris.Delivery;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    Task SplitAsync(Read read, BoardItem parent, JsonElement input)
    {
        var ordered = input.TryGetProperty("ordered", out var flag) && flag.GetBoolean();
        var branch = dispatch[parent.Id].Copy?.Branch ?? parent.Branch;
        var brief = StartBrief(parent);
        var changes = new List<Message>();
        string? after = null;
        foreach (var part in input.GetProperty("children").EnumerateArray())
        {
            string Field(string name) => part.GetProperty(name).GetString()!;
            var child = new BoardItem(parent.Repository, parent.Folder, branch, Field("title"),
                brief + "\n\n" + Field("brief"), Field("role"), parent.Workspace, parent.Id, after);
            // The parent will depend on this child. Validate every edge before
            // committing any opening, including dependencies through other trees.
            if (part.TryGetProperty("tasks", out var tasks))
                child = child with { WaitingFor = [.. Outstanding(parent, Names(tasks))] };
            var id = FormattableString.Invariant($"{read.Message.Seq}.{changes.Count + 1}");
            changes.Add(Opening(id, child));
            if (ordered) after = id;
        }
        return AnswerAsync(read, changes.Select(board.After), [.. changes]);
    }

    static string[] Names(JsonElement names) => names.EnumerateArray().Select(t => t.GetString()!).Distinct().ToArray();

    Task WaitAsync(Read read, BoardItem task, JsonElement input)
    {
        var ids = input.TryGetProperty("tasks", out var names) ? Names(names) : task.Children.ToArray();
        if (ids.Length == 0) throw new Refusal("Name tasks or split this task first.");
        var remaining = Outstanding(task, ids);
        if (remaining.Length == 0) return AnswerAsync(read, task);
        var change = WaitFor(task.Id, remaining);
        return AnswerAsync(read, board.After(change), change);
    }

    string[] Outstanding(BoardItem task, string[] ids)
    {
        // An ordered sibling and a named wait are edges in the same graph.
        var next = new Stack<string>(ids);
        var seen = new HashSet<string>();
        while (next.TryPop(out var id))
        {
            if (!seen.Add(id)) continue;
            if (id == task.Id) throw new Refusal("The task would wait on itself.", "cycle");
            if (board.Find(id) is not { } other || other.Repository != task.Repository)
                throw new Refusal($"No task {id} on this board.");
            foreach (var dependency in other.WaitingFor) next.Push(dependency);
            // A parent also needs every child to settle before it can finish.
            if (!other.Settled)
                foreach (var child in other.Children)
                    if (!board[child].Settled) next.Push(child);
        }
        return ids.Where(id => !board[id].Settled).ToArray();
    }

    static Message WaitFor(string id, IEnumerable<string> remaining) =>
        new(Waiting, id) { Body = JsonSerializer.Serialize(remaining, Wire) };

    Task SteerAsync(Read read, BoardItem task, string action, JsonElement input)
    {
        var subtree = input.TryGetProperty("subtree", out var flag) && flag.GetBoolean();
        var note = new Note(Person, action == "redirect" ? input.GetProperty("text").GetString()! : "", action);
        var body = JsonSerializer.Serialize(note, Wire);
        var targets = subtree ? board.Tree(task) : [task];
        var changes = targets.Where(t => t.Accepts(action)).Select(t => new Message(Noted, t.Id) { Body = body }).ToArray();
        if (changes.Length == 0) throw new Refusal("There is no matching task to steer.", "changed");
        if (action == "resume" && changes.Any(c => writers.ContainsKey(c.Subject)))
            throw new Refusal("Wait for the helpers to finish.", "settling");
        return AnswerAsync(read, changes.Select(board.After), changes);
    }

    static Message Offer(string task, string session, string? text = null) =>
        new(Offered, task) { Body = session, Text = text };

    IEnumerable<Message> Effects(Message change)
    {
        yield return change;
        if (change.Kind == Claimed)
        {
            var before = board[change.Subject];
            // The start may have won the race with withdrawal. A direction
            // received after dispatch was not in the brief Runtime accepted.
            if (before.Stopping) yield return Offer(before.Id, change.Body);
            else
            {
                var later = before.Notes.Take(before.Notes.Count - dispatch[before.Id].Owed.Single().Notes);
                foreach (var redirect in later.Reverse().Where(n => n.Action == "redirect"))
                    yield return Offer(before.Id, change.Body, redirect.Text);
            }
        }
        if (change.Kind == Noted)
        {
            var task = board.After(change);
            var note = task.Notes[0];
            if (note.Action == "resume" && task.RestartWriter && task.Claimable)
                yield return new(Staffing, task.Id) { Re = change.Re, Text = "resume" };
            if (note.Stops && task.Status == "checking" && !board[task.Id].Stopping)
                yield return new(DeliveryService.Cancelled, task.Id)
                {
                    Re = task.Claim, Text = dispatch[task.Id].Owed is [var call] && !InFlight(call) ? "unsent" : null,
                };
            if (task.Holder is not { } holder) yield break;
            // Runtime ends the root's helpers on Stop. A Say reaches just its
            // addressee, so offer the words to each live member separately.
            if (note.Stops) yield return Offer(task.Id, holder);
            else if (note.Action == "redirect" && !task.Stopping)
            {
                yield return Offer(task.Id, holder, note.Text);
                foreach (var (session, family) in families)
                    if (family.Root == holder && session != holder)
                        yield return Offer(task.Id, session, note.Text);
            }
        }
        if (change.Kind is not (Changed or Returned) || board.After(change) is not { Settled: true } ended) yield break;
        foreach (var waiter in board.All.Where(t => t.WaitingFor.Contains(ended.Id)))
        {
            var left = waiter.WaitingFor.Remove(ended.Id);
            // Abandoning a sibling before its turn can leave an earlier
            // predecessor outstanding. A named wait owes only the named tasks.
            if (board[ended.Id].Status == "waiting")
            {
                var prior = waiter.After;
                while (prior is not null && (prior == ended.Id || board[prior].Settled)) prior = board[prior].After;
                if (prior is not null && !left.Contains(prior)) left = left.Add(prior);
            }
            if (!left.IsEmpty) yield return WaitFor(waiter.Id, left);
            else
            {
                yield return new(Woken, waiter.Id) { Body = ended.Id };
                if (!waiter.Stopping && waiter.Holder is { } session)
                    yield return Offer(waiter.Id, session,
                        $"Task {ended.Id} ({ended.Title}) is {ended.Status}. All tasks you waited for have settled.");
            }
        }
    }
}
