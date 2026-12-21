using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Delivery;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // One way to hand work on. A child of a project's task that names neither a workspace nor a repository stays on the parent's
    // line: the parent's brief and directions before its own words, the parent's copy branch, its own claim, waits and order. Every
    // other child, and every child of plain work, is a part: a role at a place the sender's setting names (Configuration carries it
    // on the session as `delegates`, each a Delegate.Target, which the part's target is compared by), in a room or in a checkout of
    // a repository as registered, started at once with only its own words. The parent waits for every part, whatever its kind.
    Task SplitAsync(Read read, BoardItem parent, JsonElement input)
    {
        // A stop on record ends the request though its session is still going: nothing it sends starts more work.
        if (parent.Stopping) throw new Refusal("The task is being stopped; nothing more is handed out.", "stopping");
        var children = input.GetProperty("children").EnumerateArray().ToArray();
        bool IsPart(JsonElement child) => parent.Plain || child.TryGetProperty("workspace", out _) || child.TryGetProperty("repository", out _);
        var ordered = input.TryGetProperty("ordered", out var flag) && flag.GetBoolean();
        if (ordered && children.Any(IsPart)) throw new Refusal("Parts are handed out together; leave ordered out.");
        IReadOnlyList<string> named = read.Sender!.Attrs["delegates"] is Value.Texts texts ? texts.V : [];
        IReadOnlyList<string>? allowed = read.Sender.Parent is null ? null : named;
        var branch = dispatch[parent.Id].Copy?.Branch ?? parent.Branch;
        var changes = new List<Message>();
        var parts = new List<string>();
        var requests = new HashSet<(string Target, string Brief)>();
        string? after = null;
        foreach (var (child, at) in children.Select((c, i) => (c, i + 1)))
        {
            string Field(string name) => child.GetProperty(name).GetString()!;
            var (id, title, brief, role) = (FormattableString.Invariant($"{read.Message.Seq}.{at}"), Field("title"), Field("brief"), Field("role"));
            var create = child.TryGetProperty("create", out var made) && made.ValueKind == JsonValueKind.True;
            if (create && !child.TryGetProperty("repository", out _)) throw new Refusal("Name the new repository in the part.");
            var partRequest = IsPart(child);
            var files = Handed(parent, child, partRequest);
            if (!partRequest)
            {
                var line = new BoardItem(parent.Repository, parent.Folder, branch, title, Directions(parent) + "\n\n" + brief, role,
                    parent.Workspace, parent.Id, after) { Materials = files };
                // The parent will depend on this child. Validate every edge before
                // committing any opening, including dependencies through other trees.
                if (child.TryGetProperty("tasks", out var tasks)) line = line with { WaitingFor = [.. Outstanding(parent, Names(tasks))] };
                // The inherited brief may contain another agent's words. Only this child's came from the caller.
                changes.Add(Opening(id, line) with { Attrs = Attrs.None.With("partBrief", brief) });
                if (ordered) after = id;
                continue;
            }
            if (child.TryGetProperty("tasks", out _)) throw new Refusal("A part cannot wait on other tasks; hand it out when it can start.");
            var given = child.TryGetProperty("workspace", out _) ? Field("workspace") : null;
            var name = child.TryGetProperty("repository", out _) ? Field("repository") : null;
            var repository = name is not null && map.Repositories.Contains(name) ? map.Registration(name) : null;
            var workspace = given ?? (repository is null ? parent.Workspace : repository.Workspace);
            var projects = workspace is null ? null : Daoris.Configuration.Delegate.ProjectsTarget(workspace, role);
            var reaches = projects is not null && named.Contains(projects);
            var making = name is not null && repository is null;
            if (making && !(create && reaches && Scope.IsName(name!) && CopyClient.IsProjectName(name!)))
                throw Unregistered(name!, workspace, reaches, create);
            var to = To(role, workspace, name);
            var target = Daoris.Configuration.Delegate.Target(workspace, role, name)
                ?? throw new Refusal($"No one can be handed work as {to}: a part names a role and a workspace's name, which holds no / or \\.", "delegates");
            // Only a repository registered in the workspace named is one of its projects: the grant reaches no other workspace's registration.
            var covered = reaches && (making || repository is not null && repository.Workspace == workspace);
            if (!covered && allowed is not null && !allowed.Contains(target))
                throw new Refusal($"Your role's setting does not let you hand work to {to}."
                    + (allowed.Count == 0 ? " It names no one." : $" It names: {string.Join(", ", allowed)}."), "delegates");

            if (!requests.Add((target, Asked(brief, files))))
                throw new Refusal($"This list gives {to} the same request twice. Nothing was handed out. Send it once.", "unmoved");
            if (Unmoved(parent, workspace, role, name ?? "", Asked(brief, files)) is { } why) throw new Refusal(why, "unmoved");
            // A repository to be made has no folder until Copies makes it and Configuration registers it, as its part is staffed.
            var part = new BoardItem(name ?? "", repository?.Folder ?? "", repository?.Line ?? "", title, brief, role, workspace, parent.Id)
                { Part = true, Create = making, Materials = files };
            changes.Add(repository is null ? new(Opened, id) { Body = JsonSerializer.Serialize(part, Wire) } : Opening(id, part));
            changes.Add(new(Staffing, id) { Text = "open" });
            parts.Add(id);
        }
        if (parts.Count > 0) changes.Add(WaitFor(parent.Id, [.. parent.WaitingFor, .. parts]));
        return AnswerAsync(read, changes.Where(c => c.Kind == Opened).Select(board.After), [.. changes]);
    }

    // A part's repository no registration bears: refused with the names registered in its workspace, and how to make one where the grant allows.
    Refusal Unregistered(string name, string? workspace, bool reaches, bool create)
    {
        if (!reaches) return new($"{name} is not a registered repository. Register it in Settings (its repositoryFolder) first.", "delegates");
        var there = map.Repositories.Where(r => map.Registration(r).Workspace == workspace).Order(StringComparer.Ordinal).ToArray();
        return new($"{name} is not a registered repository."
            + (there.Length == 0 ? $" None is registered in {workspace}." : $" Registered in {workspace}: {string.Join(", ", there)}.")
            + (create ? " Choose a valid repository name." : " To make a new one there, add \"create\": true to the part."),
            "delegates");
    }

    static string To(string role, string? workspace, string? repository) =>
        role + (repository is null or "" ? "" : $" of {repository}") + (workspace is null ? "" : $" in {workspace}");

    static ImmutableList<Material> Handed(BoardItem parent, JsonElement child, bool part)
    {
        if (!child.TryGetProperty("materials", out var names)) return part ? [] : parent.Materials;
        var picked = ImmutableList<Material>.Empty;
        foreach (var name in names.EnumerateArray().Select(n => n.GetString()!).Distinct(StringComparer.Ordinal))
        {
            picked = picked.Add(parent.Materials.Find(m => m.Name == name)
                ?? throw new Refusal($"Task {parent.Id} has no material named {name}. " + (parent.Materials.IsEmpty ? "It has none."
                    : $"It has: {string.Join(", ", parent.Materials.Select(m => m.Name))}.") + " Nothing was handed out."));
        }
        return picked;
    }

    // A request is its words and its files: the same words with other files, or another version of one, ask something else.
    static string Asked(string words, IEnumerable<Material> files) =>
        words + string.Concat(files.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"\0{f.Name}\0{f.Text}"));

    // A hand-off moves the work on. The same words and files to the same role at the same place, compared as written, are the same
    // request: handed back up the chain they came by they only come round again, and handed out again once answered they
    // only bring back that answer, unless the person spoke or the request changed since. Other words, roles or places go out.
    string? Unmoved(BoardItem parent, string? workspace, string role, string repository, string request)
    {
        var to = To(role, workspace, repository);
        bool sameWords = false, samePlace = false;
        foreach (var up in board.Lineage(parent))
        {
            sameWords |= request == Asked(up.Request, up.Materials);
            samePlace |= up.Role == role && up.Workspace == workspace && up.Repository == repository;
        }
        if (sameWords && samePlace)
            return $"Handing {to} this request word for word sends it back up the chain it came by, where it would only come round "
                + "again; nothing was handed out. Answer it with what you have, or ask a narrower question.";
        foreach (var earlier in parent.Children.Select(c => board[c]))
        {
            if (!earlier.Part || earlier.Role != role || earlier.Workspace != workspace || earlier.Repository != repository
                || Asked(earlier.Request, earlier.Materials) != request)
                continue;
            if (!earlier.Settled && (!earlier.Stopping || earlier.Paused))
                return $"Task {earlier.Id} ({earlier.Title}) already has this request out with {to}; its answer comes back to you. Nothing was handed out.";
            var answer = parent.Notes.FindIndex(n => n.Action == Replied && n.Text.StartsWith($"Task {earlier.Id} (", StringComparison.Ordinal));
            if (earlier.Status == "done" && !earlier.Notes.Contains(Note.TooLate) && answer >= 0 &&
                !parent.Notes.Take(answer).Any(n => n.Action == "redirect" || n.Author == Person && n.Action is null))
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
        // Its parts are already waited for; by default it waits for the children on its line.
        var ids = input.TryGetProperty("tasks", out var names) ? Names(names) : task.Children.Where(c => !board[c].Part).ToArray();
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
        var note = new Note(author, action == "redirect" ? input.GetProperty("text").GetString()! : "", action, Configuration.Services.Seat(read))
            { Materials = action == "redirect" ? Supplied(input) : null };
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

    // When a request ends or changes, cancel only the work still owed to it. A nested assignment
    // receives the same stop as any other, including cancellation of checks already under way.
    IEnumerable<Message> WithdrawParts(BoardItem task, Message change, string reason)
    {
        var stop = JsonSerializer.Serialize(new Note(ServicePrefix + Member.Name, reason, "stop"), Wire);
        foreach (var part in task.Children.Select(c => board[c]).Where(c => c.Part && !c.Settled && (!c.Stopping || c.Paused) && c.ReturnTo is null))
            foreach (var effect in Effects(new(Noted, part.Id) { Re = change.Re, Body = stop }))
                yield return effect;
    }

    IEnumerable<Message> Effects(Message change)
    {
        yield return change;
        if (change is { Kind: Changed or Returning, Body: "abandoned" })
            foreach (var effect in WithdrawParts(board[change.Subject], change, Ended))
                yield return effect;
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
                    yield return Offer(before.Id, change.Body, Directed(before, redirect));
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
            if (note.Action is "redirect" or "stop")
                foreach (var effect in WithdrawParts(task, change, note.Action == "stop" ? Ended : Stale))
                    yield return effect;
            // No live session can finish a yielded plain lead: its room goes back. A part with no session comes back once the stop
            // is on record (SettleAsync); a project's checkout stays with its task.
            if (note.Action == "stop" && task is { Plain: true, Part: false, Yielding: true, Holder: null, Status: "waiting" or "ready" }
                && dispatch[task.Id].Copy is not null)
            {
                yield return new(Released, task.Id);
                yield return new(Returning, task.Id) { Body = "ready" };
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
                yield return Offer(task.Id, holder, Directed(task, note));
                foreach (var session in board.Helpers(holder))
                    yield return Offer(task.Id, session, Directed(task, note));
            }
        }
        if (change.Kind is not (Changed or Returned) || board.After(change) is not { Settled: true } ended) yield break;
        foreach (var waiter in board.All.Where(t => t.WaitingFor.Contains(ended.Id)))
        {
            var left = waiter.WaitingFor.Remove(ended.Id);
            var replied = waiter;
            if (ended.Part && ended.Parent == waiter.Id)
            {
                var reply = Reply(ended, waiter);
                replied = waiter with { Notes = waiter.Notes.Insert(0, reply) };
                yield return new(Noted, waiter.Id) { Re = change.Re, Body = JsonSerializer.Serialize(reply, Wire) };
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
                if (waiter.Stopping) continue;
                // A lead that handed parts out goes on with their replies, together: in its session while it is still there (only a
                // turn that starts from this offer can finish in place, Sessions.cs), else in a new one in the same room or checkout.
                if (waiter is { Yielding: true, Holder: { } lead, Paused: false })
                    yield return Offer(waiter.Id, lead, "All your parts have returned. Continue the request with their replies."
                        + BriefNotes(replied, repliesOnly: true)) with { Re = waiter.Handed };
                else if (waiter is { Yielding: true, Holder: null, Paused: false, LastSession: not null })
                    yield return new(Staffing, waiter.Id) { Re = change.Re ?? 0, Text = "woken" };
                // Work on its line it waited for wakes a live holder with word of the last one.
                else if (waiter is { Yielding: false, Holder: { } session })
                    yield return Offer(waiter.Id, session,
                        $"Task {ended.Id} ({ended.Title}) is {ended.Status}. All tasks you waited for have settled.");
            }
        }
    }
}
