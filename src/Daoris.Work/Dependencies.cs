using System.Text.Json;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    Task SplitAsync(Read read, BoardItem parent, JsonElement input)
    {
        var ordered = input.TryGetProperty("ordered", out var flag) && flag.GetBoolean();
        var branch = parent.Copy?.Branch ?? parent.Branch;
        var brief = parent.StartBrief;
        var changes = new List<Message>();
        string? after = null;
        foreach (var part in input.GetProperty("children").EnumerateArray())
        {
            string Field(string name) => part.GetProperty(name).GetString()!;
            var child = new BoardItem(parent.Repository, parent.Folder, branch, Field("title"),
                brief + "\n\n" + Field("brief"), Field("role"), parent.Workspace, parent.Id, after);
            var id = FormattableString.Invariant($"{read.Message.Seq}.{changes.Count + 1}");
            changes.Add(new(Opened, id) { Body = JsonSerializer.Serialize(child, Wire) });
            if (ordered) after = id;
        }
        return AnswerAsync(read, changes.Select(board.After), [.. changes]);
    }

    Task WaitAsync(Read read, BoardItem task, JsonElement input)
    {
        var ids = input.TryGetProperty("tasks", out var names)
            ? names.EnumerateArray().Select(t => t.GetString()!).Distinct().ToArray()
            : task.Children.ToArray();
        if (ids.Length == 0) throw new Refusal("Name tasks or split this task first.");

        // An ordered sibling and a named wait are edges in the same graph.
        var next = new Stack<string>(ids);
        var seen = new HashSet<string>();
        while (next.TryPop(out var id))
        {
            if (!seen.Add(id)) continue;
            if (id == task.Id) throw new Refusal("The task would wait on itself.");
            if (board.Find(id) is not { } other || other.Repository != task.Repository)
                throw new Refusal($"No task {id} on this board.");
            foreach (var dependency in other.WaitingFor) next.Push(dependency);
        }
        var remaining = ids.Where(id => !board[id].Settled).ToArray();
        if (remaining.Length == 0) return AnswerAsync(read, task);
        var change = WaitFor(task.Id, remaining);
        return AnswerAsync(read, board.After(change), change);
    }

    static Message WaitFor(string id, IEnumerable<string> remaining) =>
        new(Waiting, id) { Body = JsonSerializer.Serialize(remaining, Wire) };

    Task SteerAsync(Read read, BoardItem task, string action, JsonElement input)
    {
        var subtree = input.TryGetProperty("subtree", out var flag) && flag.GetBoolean();
        var note = new Note(Person, action == "redirect" ? input.GetProperty("text").GetString()! : "", action);
        var body = JsonSerializer.Serialize(note, Wire);
        var targets = subtree ? board.Tree(task) : [task];
        var changes = targets.Where(t => !t.Settled && t.ReturnTo is null).Select(t => new Message(Noted, t.Id) { Body = body }).ToArray();
        if (changes.Length == 0) throw new Refusal("There is no unfinished task to steer.");
        return AnswerAsync(read, changes.Select(board.After), changes);
    }

    Message ToSession(string kind, string session, string key, string text = "") =>
        new(kind, session) { Request = true, Key = $"work/{key}/{session}", Deadline = writes.Deadline, Body = text };

    // A denied send undoes the whole unit. Replace only that offer, once,
    // so a gate on Say cannot prevent even a copy return from settling.
    bool ReplaceDeniedWake(Message[] messages, Sent[] sent)
    {
        var i = Array.FindIndex(sent, s => s.Verdict is Verdict.Denied or Verdict.Unread);
        if (i < 0 || i == messages.Length || messages[i].Kind != Say) return false;
        var session = messages[i].Subject;
        var wake = messages.FirstOrDefault(m => m.Kind == Woken && board[m.Subject].Holder == session);
        if (wake is null) return false;
        var note = new Note(ServicePrefix + Member.Name, $"Could not notify session {session}. {sent[i].Reason}");
        messages[i] = new(Noted, wake.Subject) { Body = JsonSerializer.Serialize(note, Wire) };
        return true;
    }

    IEnumerable<Message> Effects(Message change)
    {
        yield return change;
        if (change.Kind == Noted)
        {
            var task = board.After(change);
            var note = task.Notes[0];
            if (note.Action is null || task.Holder is not { } holder) yield break;
            // Runtime ends the root's helpers on Stop. A Say reaches just its
            // addressee, so offer the words to each live member separately.
            if (note.Action == "stop") yield return ToSession(Stop, holder, $"stop/{change.Re}");
            else
            {
                yield return ToSession(Say, holder, $"redirect/{change.Re}", note.Text);
                foreach (var (session, family) in families)
                    if (family.Root == holder && session != holder)
                        yield return ToSession(Say, session, $"redirect/{change.Re}", note.Text);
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
                if (prior is not null) left = left.Add(prior);
            }
            if (!left.IsEmpty) yield return WaitFor(waiter.Id, left);
            else
            {
                yield return new(Woken, waiter.Id) { Body = ended.Id };
                if (waiter.Holder is { } session)
                    yield return ToSession(Say, session, $"wake/{waiter.Id}/{ended.Id}",
                        $"Task {ended.Id} ({ended.Title}) is {ended.Status}. All tasks you waited for have settled.");
            }
        }
    }
}
