using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class Team
{
    // One way to hand work on. Every child is a part: a role at a place, started by itself with its own words, the files it names and the results it
    // needs, its own result owed to this task. A child of a project's task that names neither a workspace nor a repository works within its lead's
    // line and is given the request it serves there (Grounds.Within). Any other place is one the sender's setting names (Configuration carries it on
    // the session as `delegates`, each a Delegate.Target, which the part's target is compared by): a room, or a checkout of a repository as
    // registered. What was asked here goes there only in the words the sender chose. Files are those the names stand for that this task does not hold.
    internal Message[] HandOut(BoardItem lead, JsonElement input, long seq, IReadOnlyList<string> named, string author, IReadOnlyDictionary<string, KeptFile> files)
    {
        var person = SessionOf(author) is null;
        // A stop on record ends the request though its session is still going: nothing it sends starts more work.
        if (lead.Stopping) throw new Refusal("The task is being stopped; nothing more is handed out.", "stopping");
        var children = input.GetProperty("children").EnumerateArray().ToArray();
        var ids = children.Select((_, at) => FormattableString.Invariant($"{seq}.{at + 1}")).ToArray();
        var needs = Needed(lead, children, ids, input.TryGetProperty("ordered", out var flag) && flag.GetBoolean());
        // What came with the request itself goes to the parts that name it.
        var along = Supplied(input, lead, files) ?? [];
        var changes = new List<Message>();
        var requests = new HashSet<(string? Workspace, string? Room, string Role, string? Companion, string Repository, string Words)>();
        foreach (var (child, at) in children.Select((c, i) => (c, i)))
        {
            string? Given(string name) => child.TryGetProperty(name, out var value) ? value.GetString() : null;
            var (title, brief, role) = (Given("title")!, Given("brief")!, Given("role")!);
            var create = child.TryGetProperty("create", out var made) && made.ValueKind == JsonValueKind.True;
            var (name, room) = (Given("repository"), Given("room")?.Trim());
            if (create && name is null) throw new Refusal("Name the new repository in the part.");
            var part = !lead.Plain && !lead.Talks && name is null && room is null && Given("workspace") is null
                ? new BoardItem(lead.Repository, lead.Folder, Base(lead), title, brief, role, lead.Workspace, lead.Id) { Within = true }
                : Placed(lead, title, brief, role, Given("workspace"), room, name ?? (lead.Talks && !lead.Plain && room is null && Given("workspace") is null ? lead.Repository : null), create, named, person);
            part = part with { Companion = Given("companion"), Materials = Handed(lead, child, along, files), Needs = needs[at] };
            // A conversation is no task to be a part of, so the part names it instead.
            if (lead.Talks) part = part with { Parent = null, Conversation = lead.Conversation };
            var (to, words) = (Grounds.To(part), Asked(brief, part.Materials));
            if (!requests.Add((part.Workspace, part.Room, role, part.Companion, part.Repository, words)))
                throw new Refusal($"This list gives {to} the same request twice. Nothing was handed out. Send it once.", "unmoved");
            if (Unmoved(lead, part, to, words) is { } why) throw new Refusal(why, "unmoved");
            changes.Add(Opening(ids[at], part, author));
            // What it needs may be back already, from a part handed out before.
            changes.AddRange(part.Needs.Where(n => Board.Find(n) is { Settled: true }).Select(n => Noting(ids[at], Grounds.Reply(Board[n], part with { Id = ids[at] }))));
        }
        return [.. changes];
    }

    /// <summary>The branch a task's checkout starts from. A part within its lead's line starts from what the lead has committed.</summary>
    internal string Base(BoardItem task) => jobs[task.Id].Copy?.Branch ?? From(task);
    internal string From(BoardItem task) => task.Within ? Base(Board[task.Parent!]) : task.Branch;

    // What each part starts with: the part before it where the list is ordered, and those it names, a part of the same list by its title and any
    // other task by its id.
    ImmutableList<string>[] Needed(BoardItem lead, JsonElement[] children, string[] ids, bool ordered)
    {
        var titles = children.Select(c => c.GetProperty("title").GetString()!).ToArray();
        var behind = Board.Behind(lead.Id);
        var needs = children.Select((child, at) =>
        {
            var named = child.TryGetProperty("tasks", out var tasks) ? Names(tasks).Select(One) : [];
            return ImmutableList.CreateRange((ordered && at > 0 ? named.Prepend(ids[at - 1]) : named).Distinct());
        }).ToArray();
        for (var at = 0; at < needs.Length; at++)
        {
            var seen = new HashSet<string>();
            var next = new Stack<string>(needs[at]);
            while (next.TryPop(out var id))
                if (id == ids[at]) throw Cycle();
                else if (seen.Add(id) && Array.IndexOf(ids, id) is >= 0 and var other) foreach (var need in needs[other]) next.Push(need);
        }
        return needs;

        string One(string name)
        {
            var same = ids.Where((_, i) => titles[i] == name).ToArray();
            if (same.Length > 1) throw new Refusal($"Two parts in this list are titled {name}. Give each a title of its own.");
            if (same.Length == 1) return same[0];
            var task = OnBoard(lead, name, behind);
            return task.Status == "abandoned" && task.Settled
                ? throw new Refusal($"Task {name} ({task.Title}) came back without an answer. Send it on with redirect first, if you have the tool, or leave it out.") : name;
        }
    }

    // A task this one can wait for: a part it handed out, or another request on its board that does not wait for it in turn.
    BoardItem OnBoard(BoardItem task, string id, HashSet<string> behind) =>
        Board.Find(id) is not { } other || (task.Talks ? other.Conversation != task.Conversation
                : other.Parent != task.Id && !Board.Beside(task, other))
            ? throw new Refusal(task.Talks ? $"No part {id}: name another part of this list by its title, or one handed out before by its id."
                : task.Plain ? $"No task {id} here: name another part of this list by its title, or a part handed out before or another request of this workspace by its id."
                : $"No task {id} on this board.")
        : behind.Contains(id) ? throw Cycle() : other;

    static Refusal Cycle() => new("The task would wait on itself.", "cycle");

    // A part's place: where the sender's setting lets it reach, in a room or a registered repository, or one to be made where the setting allows.
    // The person needs no setting for either.
    BoardItem Placed(BoardItem lead, string title, string brief, string role, string? given, string? room, string? name, bool create, IReadOnlyList<string> named, bool person)
    {
        var repository = name is not null && Map.Repositories.Contains(name) ? Map.Registration(name) : null;
        var workspace = given ?? (repository is null ? lead.Workspace : repository.Workspace);
        // A part that names no place stays in the room it is handed out from.
        if (given is null && name is null && (room ?? lead.Room) == lead.Room) room = lead.Room;
        else if (NoRoom(room, workspace, name) is { } amiss) throw amiss;
        bool Projects(string? at) => Daoris.Configuration.Delegate.ProjectsTarget(at, role) is { } all && named.Contains(all);
        var any = Projects(null);
        var reaches = any || workspace is not null && Projects(workspace);
        var making = name is not null && repository is null;
        if (making && !(create && (reaches || person) && workspace is not null && Scope.IsName(name!) && CopyClient.IsProjectName(name!)))
            throw Unregistered(name!, workspace, reaches || person, create);
        var to = Grounds.To(role, workspace, name, room);
        var target = Daoris.Configuration.Delegate.Target(workspace, role, name, room)
            ?? throw new Refusal($"No one can be handed work as {to}: a part names a role and a workspace's name, which holds no / or \\.", "delegates");
        // Only a repository registered in the workspace named is one of its projects: the grant reaches no other workspace's registration.
        // A workspace is a project without one too, where the grant is for any.
        var covered = reaches && (making || repository is not null && repository.Workspace == workspace || any && name is null && workspace is not null)
            // A room is part of its workspace, so whoever may be handed work there may be handed it in any of its rooms.
            || room is not null && named.Contains(Daoris.Configuration.Delegate.Target(workspace, role)!);
        if (!covered && !person && !named.Contains(target))
            throw new Refusal($"Your role's setting does not let you hand work to {to}."
                + (named.Count == 0 ? " It names no one." : $" It names: {string.Join(", ", named.Select(Daoris.Configuration.Delegate.Reads))}."), "delegates");
        // A repository to be made has no folder until Copies makes it and Configuration registers it, as its part is staffed.
        return new(name ?? "", repository?.Folder ?? "", repository?.Line ?? "", title, brief, role, workspace, lead.Id) { Create = making, Room = room };
    }

    /// <summary>Why work cannot go to the room named, or null where it can or none is.</summary>
    internal static Refusal? NoRoom(string? room, string? workspace, string? repository)
    {
        const string code = "delegates";
        return room is null ? null
            : repository is not null ? new($"Room {room} takes no repository. Name the room or the repository, not both.", code)
            : workspace is null ? new($"Name the workspace that room {room} is in. A new name opens one.", code)
            : new[] { room, workspace }.FirstOrDefault(name => !Scope.IsName(name)) is { } wrong
                ? new($"\"{wrong}\" names no room or workspace: a name is not blank, holds no / or \\ and does not end .grants.", code) : null;
    }

    // A part's repository no registration bears: refused with the names registered in its workspace, and how to make one where the grant allows.
    Refusal Unregistered(string name, string? workspace, bool reaches, bool create)
    {
        if (!reaches) return new($"{name} is not a registered repository. Register it in Settings (its repositoryFolder) first.", "delegates");
        var there = Map.Repositories.Where(r => workspace is null || Map.Registration(r).Workspace == workspace).Order(StringComparer.Ordinal)
            .Select(r => workspace is null && Map.Registration(r).Workspace is { } at ? $"{r} in {at}" : r).ToArray();
        var where = workspace is null ? "" : $" in {workspace}";
        return new($"{name} is not a registered repository."
            + (there.Length == 0 ? $" None is registered{where}." : $" Registered{where}: {string.Join(", ", there)}.")
            + (workspace is null ? " A new one needs the workspace it belongs to and \"create\": true in the part."
                : create ? " Choose a valid repository name." : " To make a new one there, add \"create\": true to the part."),
            "delegates");
    }

    static ImmutableList<Material> Handed(BoardItem lead, JsonElement child, ImmutableList<Material> along, IReadOnlyDictionary<string, KeptFile> files) => !child.TryGetProperty("materials", out var names) ? []
        : Once(names.EnumerateArray().Select(n => n.GetString()!).Distinct(StringComparer.Ordinal).Select(name => along.Find(m => m.Name == name) ?? File(lead, name, files)
            ?? throw new Refusal(NoFile(lead, name) + " Nothing was handed out.")), "Nothing was handed out.");

    // The files of one batch, each under a name of its own.
    static ImmutableList<Material> Once(IEnumerable<Material> materials, string nothing)
    {
        ImmutableList<Material> given = [.. materials];
        return given.GroupBy(f => f.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice
            ? throw new Refusal($"Two materials in this batch are named {twice.Key}. {nothing} Give each file once, under a name of its own.") : given;
    }

    // What a name stands for: a file that came with this request, else one of the task's own in its current version, else the newest an answer brought
    // it. The words an agent was given also say where each is, so that place names it too.
    static Material? File(BoardItem? task, string name, IReadOnlyDictionary<string, KeptFile>? files = null) =>
        files?.GetValueOrDefault(name) is { } given ? Whole(given)
        : task?.Materials.Find(m => m.Name == name || m.File?.Place == name) ?? task?.Notes.Where(n => n.Files is not null && Grounds.Newest(task, n))
            .SelectMany(n => n.Files!.Where(f => f.Name == name || f.Place == name).Select(f => Whole(f) with { From = n.Session is { } run ? SessionPrefix + run : n.Author }))
            .FirstOrDefault();

    // A file from an agent's folder goes under its own name, as the person's do, so a new version replaces the one it was made from.
    static Material Whole(KeptFile file) => new(file.Name[(file.Name.LastIndexOf('/') + 1)..], "") { File = file };

    internal static bool Holds(BoardItem? task, string name) => File(task, name) is not null;

    internal static string NoFile(BoardItem task, string name) => $"{(task.Talks ? "This conversation" : $"Task {task.Id}")} has no material named {name}. " + (task.Materials.IsEmpty ? "It has none."
        : $"It has: {string.Join(", ", task.Materials.Select(m => m.Name))}.");

    // A request is its words and its files: the same words with other files, or another version of one, ask something else.
    static string Asked(string words, IEnumerable<Material> files) =>
        words + string.Concat(files.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"\0{f.Name}\0{f.Content}"));

    // A role can take another question. Compare the destination and the request on the same assignment.
    string? Unmoved(BoardItem lead, BoardItem part, string to, string words)
    {
        bool Same(BoardItem earlier) => earlier.Role == part.Role && earlier.Companion == part.Companion
            && earlier.Workspace == part.Workspace && earlier.Room == part.Room
            && earlier.Repository == part.Repository && Asked(earlier.Request, earlier.Materials) == words;
        if (Board.Lineage(lead).Any(Same))
            return $"Handing {to} this request word for word sends it back up the chain it came by, where it would only come round "
                + "again; nothing was handed out. Answer it with what you have, or ask a narrower question.";
        foreach (var earlier in lead.Children.Select(c => Board[c]).Where(Same))
        {
            if (!earlier.Settled && (!earlier.Stopping || earlier.Paused))
                return $"Task {earlier.Id} ({earlier.Title}) already has this request out with {to}; its answer comes back to you. Nothing was handed out.";
            if (earlier.Answered && !Board.Outdated(earlier))
                return $"Task {earlier.Id} ({earlier.Title}) already answered this request from {to}, and its answer is in your {(lead.Talks ? "conversation" : "brief")}; "
                    + "nothing was handed out. Use that answer. For more from the same work, send that task on with redirect, if you have the tool.";
        }
        return null;
    }

    static string[] Names(JsonElement names) => [.. names.EnumerateArray().Select(t => t.GetString()!).Distinct()];

    /// <summary>A wait on other requests of the same board, or null where all of them are done. Parts are waited for already.</summary>
    internal Message? Wait(BoardItem task, JsonElement input)
    {
        var behind = Board.Behind(task.Id);
        var left = Names(input.GetProperty("tasks")).Where(id => !OnBoard(task, id, behind).Settled).Except(task.WaitingFor).ToArray();
        return left.Length == 0 ? null : new(WorkProtocol.Waiting, task.Id) { Body = JsonSerializer.Serialize(left, Wire) };
    }

    // One path for every steer: signed by whoever gave it, the person or a lead's session, whose words are never the person's.
    // A lead passes on a file of its own task by name alone, as it now stands.
    internal Message[] Steer(BoardItem task, string action, JsonElement input, string author, string? seat, BoardItem? lead, IReadOnlyDictionary<string, KeptFile> files)
    {
        var redirect = action == "redirect";
        var body = JsonSerializer.Serialize(new Note(author, redirect ? input.GetProperty("text").GetString()! : "", action, seat)
            { Materials = redirect ? Supplied(input, lead, files) : null }, Wire);
        BoardItem[] targets = input.TryGetProperty("subtree", out var flag) && flag.GetBoolean() ? [.. Board.SteeringTargets(task)] : [task];
        var changes = targets.Where(t => Board.Accepts(t, action)).Select(t => new Message(Noted, t.Id) { Body = body }).ToArray();
        if (changes.Length > 0) return changes;
        throw action == "resume" && targets.Any(t => t.Paused && t.Settling) ? HelpersBusy()
            : new Refusal(redirect && task is { Part: true, Settled: true }
                ? $"Task {task.Id} is over, and the task it answered can use no more from it. Change task {task.Parent} instead."
                : "There is no matching task to steer.", "changed");
    }

    /// <summary>Somebody else goes on with this task. <paramref name="self"/> is an agent that asks for it, who takes it on by naming nobody, as what it is here: in its own
    /// role, on that role's model, and never quietly on those of whoever had it. A role alone is then the role it takes it in. What it was told about the work goes
    /// along as a change of the request, so the reader has it too.</summary>
    internal Message[] Reassign(BoardItem task, JsonElement input, string author, string? seat, Hands? self, bool lead, IReadOnlyList<string> named)
    {
        string? Given(string key) => input.TryGetProperty(key, out var value) ? value.GetString()!.Trim() : null;
        var (role, companion) = (Given("role"), Given("companion"));
        if (role is null && companion is null && self is null) throw new Refusal("Name who goes on with it: a companion, a role or both.");
        // The same role is not the same one. An agent that is nobody in particular is its role alone.
        var itself = self is not null && (companion is null ? self.Companion is not null || (role ?? self.Role) == self.Role : companion == self.Companion);
        var to = itself ? self! with { Role = role ?? self.Role } : new Hands(role ?? task.Role, companion);
        if (!task.CanReassign)
            throw new Refusal(task.Settled || task.ReturnTo is not null ? $"Task {task.Id} is over ({task.ReturnTo ?? task.Status}). New words send it on, with redirect, if you have the tool."
                : $"Task {task.Id} is {task.DisplayState}. Somebody else can go on with it once it has come back.");
        if (task.Holder is not null && task.Due != Reassigned && to == new Hands(task.Role, task.Companion)) throw new Refusal("They have it already.");
        // Taking work on is not lifting a pause. Whoever may do that has resume for it.
        if (author != Person && task.Paused) throw new Refusal($"Task {task.Id} is paused, and stays so until the person resumes it, or its lead with resume. Nothing was changed.");
        // It takes work on in its own role or in the one the work was given. Giving it to anybody else is handing work out, and goes by the rule of split: a part on the
        // lead's own line goes to any role, and everything else to whom the agent's setting names.
        if (author != Person && !(itself && (to.Role == self!.Role || to.Role == task.Role)) && !(lead && task.Within))
            Placed(task, task.Title, task.Brief, to.Role, task.Workspace, task.Room, task.Plain ? null : task.Repository, create: false, named, person: false);
        var change = Noting(task.Id, new(author, "", Reassigned, seat) { To = to });
        // A writer passes progress to the next writer. Only the person, their conversation or a lead can change what the reader judges by.
        var direction = author == Person || self is not null || lead;
        return Given("text") is { } words ? [Noting(task.Id, new(author, words, direction ? "redirect" : null, seat)), change] : [change];
    }

    internal static Refusal HelpersBusy() => new("Wait for the helpers to finish.", "settling");

    // The files an open or a change hands over, each under a name of its own within the batch; their source is whoever sent them.
    internal static ImmutableList<Material>? Supplied(JsonElement input, BoardItem? from, IReadOnlyDictionary<string, KeptFile> files) =>
        !input.TryGetProperty("materials", out var given) ? null
        : Once(given.Deserialize<Material[]>(Wire)!.Select(f => f.Text is not null ? f : File(from, f.Name, files)
            ?? throw new Refusal((from is null ? $"Give {f.Name} itself, or its text." : NoFile(from, f.Name)) + " Nothing was changed.")), "Nothing was changed.");
}
