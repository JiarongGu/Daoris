using System.Text.Json;
using Daoris.Kernel;
using Daoris.Delivery;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    Task SplitAsync(Read read, BoardItem parent, JsonElement input)
    {
        // A stop on record ends the request though its session is still going: nothing it sends starts more work.
        if (parent.Stopping) throw new Refusal("The task is being stopped; nothing more is handed out.", "stopping");
        if (parent.Plain) return DelegateAsync(read, parent, input);
        var ordered = input.TryGetProperty("ordered", out var flag) && flag.GetBoolean();
        var branch = dispatch[parent.Id].Copy?.Branch ?? parent.Branch;
        var brief = StartBrief(parent);
        var changes = new List<Message>();
        string? after = null;
        foreach (var part in input.GetProperty("children").EnumerateArray())
        {
            string Field(string name) => part.GetProperty(name).GetString()!;
            if (part.TryGetProperty("workspace", out _)) throw new Refusal("A project's children stay on its line; leave the workspace out.");
            var child = new BoardItem(parent.Repository, parent.Folder, branch, Field("title"),
                brief + "\n\n" + Field("brief"), Field("role"), parent.Workspace, parent.Id, after);
            // The parent will depend on this child. Validate every edge before
            // committing any opening, including dependencies through other trees.
            if (part.TryGetProperty("tasks", out var tasks))
                child = child with { WaitingFor = [.. Outstanding(parent, Names(tasks))] };
            var id = FormattableString.Invariant($"{read.Message.Seq}.{changes.Count + 1}");
            // The inherited brief may contain another agent's words. Only this part came from the caller.
            changes.Add(Opening(id, child) with { Attrs = Attrs.None.With("partBrief", Field("brief")) });
            if (ordered) after = id;
        }
        return AnswerAsync(read, changes.Select(board.After), [.. changes]);
    }

    // Plain work hands its parts out: each to a role at a place the sender's setting names (Configuration carries it on the
    // session as `delegates`, each its Delegate.Target, which a part's target is compared by), started at once with only its own words; the parent waits for every part.
    Task DelegateAsync(Read read, BoardItem parent, JsonElement input)
    {
        if (input.TryGetProperty("ordered", out _)) throw new Refusal("Parts of plain work are handed out together; leave ordered out.");
        IReadOnlyList<string>? allowed = read.Sender!.Parent is null ? null : read.Sender.Attrs["delegates"] is Value.Texts texts ? texts.V : [];
        var changes = new List<Message>();
        var ids = new List<string>();
        var requests = new HashSet<(string Target, string Brief)>();
        foreach (var part in input.GetProperty("children").EnumerateArray())
        {
            string Field(string name) => part.GetProperty(name).GetString()!;
            if (part.TryGetProperty("tasks", out _)) throw new Refusal("A part cannot wait on other tasks; hand it out when it can start.");
            var workspace = part.TryGetProperty("workspace", out _) ? Field("workspace") : parent.Workspace;
            var role = Field("role");
            var target = Daoris.Configuration.Delegate.Target(workspace, role)
                ?? throw new Refusal($"No one can be handed work as {role} in {workspace}: a part names a role and a workspace's name, which holds no / or \\.", "delegates");
            if (allowed is not null && !allowed.Contains(target))
                throw new Refusal($"Your role's setting does not let you hand work to {role}" + (workspace is null ? "." : $" in {workspace}.")
                    + (allowed.Count == 0 ? " It names no one." : $" It names: {string.Join(", ", allowed)}."), "delegates");
            var brief = Field("brief");
            if (!requests.Add((target, brief)))
                throw new Refusal($"This list gives {target} the same request twice. Nothing was handed out. Send it once.", "unmoved");
            if (Unmoved(parent, workspace, role, brief) is { } why) throw new Refusal(why, "unmoved");
            var id = FormattableString.Invariant($"{read.Message.Seq}.{changes.Count / 2 + 1}");
            var child = new BoardItem("", "", "", Field("title"), brief, role, workspace, parent.Id);
            changes.Add(new(Opened, id) { Body = JsonSerializer.Serialize(child, Wire) });
            changes.Add(new(Staffing, id) { Text = "open" });
            ids.Add(id);
        }
        changes.Add(WaitFor(parent.Id, [.. parent.WaitingFor, .. ids]));
        return AnswerAsync(read, changes.Where(c => c.Kind == Opened).Select(board.After), [.. changes]);
    }

    // A hand-off moves the work on. The same words to the same role at the same place, compared as written, are the same
    // request: handed back up the chain they came by they only come round again, and handed out again once answered they
    // only bring back that answer, unless the person spoke or the request changed since. Other words, roles or places go out.
    string? Unmoved(BoardItem parent, string? workspace, string role, string brief)
    {
        var to = role + (workspace is null ? "" : $" in {workspace}");
        bool sameWords = false, samePlace = false;
        foreach (var up in board.Lineage(parent))
        {
            sameWords |= brief == up.Request;
            samePlace |= up.Role == role && up.Workspace == workspace;
        }
        if (sameWords && samePlace)
            return $"Handing {to} this request word for word sends it back up the chain it came by, where it would only come round "
                + "again; nothing was handed out. Answer it with what you have, or ask a narrower question.";
        foreach (var earlier in parent.Children.Select(c => board[c]))
        {
            if (!earlier.Part || earlier.Role != role || earlier.Workspace != workspace || earlier.Request != brief) continue;
            if (!earlier.Settled && (!earlier.Stopping || earlier.Paused))
                return $"Task {earlier.Id} ({earlier.Title}) already has this request out with {to}; its answer comes back to you. Nothing was handed out.";
            var answer = parent.Notes.FindIndex(n => n.Action == Replied && n.Text.StartsWith($"Task {earlier.Id} (", StringComparison.Ordinal));
            if (earlier.Status == "done" && answer >= 0 && !parent.Notes.Take(answer).Any(n => n.Action == "redirect" || n.Author == Person && n.Action is null))
                return $"Task {earlier.Id} ({earlier.Title}) already answered this request from {to}, and its answer is in your brief; "
                    + "nothing was handed out. Use that answer, or ask something else or do it another way.";
        }
        return null;
    }

    static string[] Names(JsonElement names) => names.EnumerateArray().Select(t => t.GetString()!).Distinct().ToArray();

    Task WaitAsync(Read read, BoardItem task, JsonElement input)
    {
        // Plain work waits on the parts it hands out, which split already waits for; another request is not its to wait on.
        if (task.Plain) throw new Refusal("Plain work waits only for the parts it hands out, and split already waits for them.");
        var ids = input.TryGetProperty("tasks", out var names) ? Names(names) : task.Children.ToArray();
        if (ids.Length == 0) throw new Refusal("Name tasks or split this task first.");
        var remaining = Outstanding(task, ids);
        if (remaining.Length == 0) return AnswerAsync(read, task);
        var change = WaitFor(task.Id, remaining);
        return AnswerAsync(read, board.After(change), change);
    }

    string[] Outstanding(BoardItem task, string[] ids)
    {
        var targets = board.Targets(task);
        foreach (var id in ids)
        {
            if (targets.Contains(id)) continue;
            if (board.Find(id)?.Repository != task.Repository)
                throw new Refusal($"No task {id} on this board.");
            throw new Refusal("The task would wait on itself.", "cycle");
        }
        return ids.Where(id => !board[id].Settled).ToArray();
    }

    static Message WaitFor(string id, IEnumerable<string> remaining) =>
        new(Waiting, id) { Body = JsonSerializer.Serialize(remaining, Wire) };

    const string Stale = "The request this part was handed out for has changed, so it was stopped; its lead starts again with the change.";
    const string Ended = "The request this part was handed out for was stopped, so it was stopped too.";

    static Refusal HelpersBusy() => new("Wait for the helpers to finish.", "settling");

    // One path for every steer: signed by whoever gave it, the person or a lead's session, whose words are never the person's.
    Task SteerAsync(Read read, BoardItem task, string action, JsonElement input, string author)
    {
        var subtree = input.TryGetProperty("subtree", out var flag) && flag.GetBoolean();
        var note = new Note(author, action == "redirect" ? input.GetProperty("text").GetString()! : "", action, Configuration.Services.Seat(read));
        var body = JsonSerializer.Serialize(note, Wire);
        var targets = subtree ? board.SteeringTargets(task) : [task];
        var changes = targets.Where(t => t.Accepts(action)).Select(t => new Message(Noted, t.Id) { Body = body }).ToArray();
        if (changes.Length == 0)
            throw action == "resume" && targets.Any(t => t.Paused && t.Settling)
                ? HelpersBusy() : new Refusal("There is no matching task to steer.", "changed");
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
            // A steer that restarts a writer staffs as Resume does. A redirect sends back a
            // claimable task its last writer left ready, ready to land or with the person.
            if (note.Action == "resume" && task.RestartWriter && task.Claimable
                || note.Action == "redirect" && !task.Paused && task.LastSession is not null &&
                    (task.Claimable || task.Plain && !task.Stopping && task.Status is "checking" or "done"))
                yield return new(Staffing, task.Id) { Re = change.Re, Text = note.Action };
            // A change of the request (the person's, or a lead's of a part it handed out) makes the parts still out stale at their
            // source, and a stop of the request (the person's, a lead's, or Work's of a part that handed out parts of its own) ends
            // them: Work stops them, a change of the request and not another decision of the person's, and their late replies cannot answer it.
            if (task.Plain && note.Action is "redirect" or "stop")
                foreach (var part in task.Children.Select(c => board[c]).Where(c => c.Part && !c.Settled && (!c.Stopping || c.Paused) && c.ReturnTo is null))
                    foreach (var effect in Effects(new(Noted, part.Id) { Re = change.Re,
                        Body = JsonSerializer.Serialize(new Note(ServicePrefix + Member.Name, note.Action == "stop" ? Ended : Stale, "stop"), Wire) }))
                        yield return effect;
            // No live session can finish a yielded lead or a paused part. Let the return wake its lead.
            if (note.Action == "stop" && task is { Holder: null, Status: "waiting" or "ready" } &&
                (task.Yielding || task.Part) && dispatch[task.Id].Copy is not null)
            {
                yield return new(Released, task.Id);
                yield return new(Returning, task.Id) { Body = task.Part ? "abandoned" : "ready" };
            }
            var unsent = dispatch[task.Id].Owed is [var call] && !InFlight(call);
            if (note.Stops && task.Status == "checking" && !board[task.Id].Stopping)
                yield return new(DeliveryService.Cancelled, task.Id) { Re = task.Claim, Text = unsent ? "unsent" : null };
            // A change while Delivery checks a project's old request withdraws that check by the stop's own path; the writer
            // starts again with the change once Delivery has let go, at once if it never had the submission.
            else if (task.Redirecting && !board[task.Id].Redirecting)
            {
                yield return new(DeliveryService.Cancelled, task.Id) { Re = task.Claim, Text = unsent ? "unsent" : null };
                if (unsent) yield return new(Staffing, task.Id) { Re = change.Re, Text = "redirect" };
            }
            if (task.Holder is not { } holder) yield break;
            // Runtime ends the root's helpers on Stop. A Say reaches just its
            // addressee, so offer the words to each live member separately.
            if (note.Stops) yield return Offer(task.Id, holder);
            else if (note.Action == "redirect" && !task.Stopping)
            {
                yield return Offer(task.Id, holder, note.Text);
                foreach (var session in board.Helpers(holder))
                    yield return Offer(task.Id, session, note.Text);
            }
        }
        if (change.Kind is not (Changed or Returned) || board.After(change) is not { Settled: true } ended) yield break;
        foreach (var waiter in board.All.Where(t => t.WaitingFor.Contains(ended.Id)))
        {
            var left = waiter.WaitingFor.Remove(ended.Id);
            if (ended.Part && ended.Parent == waiter.Id)
            {
                var reply = Reply(ended, waiter);
                yield return new(Noted, waiter.Id) { Re = change.Re, Body = JsonSerializer.Serialize(reply, Wire) };
                // A lead can still be in its session, waiting for an answer. Deliver the replies together.
                // Only a turn that starts from this offer can finish in place (Sessions.cs).
                if (left.IsEmpty && !waiter.Stopping && !waiter.Paused && waiter.Holder is { } lead)
                {
                    var replies = BriefNotes(waiter with { Notes = waiter.Notes.Insert(0, reply) }, repliesOnly: true);
                    yield return Offer(waiter.Id, lead, "All your parts have returned. Continue the request with their replies."
                        + replies) with { Re = waiter.Handed };
                }
            }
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
                // Plain work that ended its turn while its parts were out starts again with their replies.
                if (waiter is { Plain: true, Holder: null, Stopping: false, Paused: false } && waiter.LastSession is not null)
                    yield return new(Staffing, waiter.Id) { Re = change.Re ?? 0, Text = "woken" };
                if (!waiter.Stopping && !waiter.Plain && waiter.Holder is { } session)
                    yield return Offer(waiter.Id, session,
                        $"Task {ended.Id} ({ended.Title}) is {ended.Status}. All tasks you waited for have settled.");
            }
        }
    }
}
