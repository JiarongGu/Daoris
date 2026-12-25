using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

/// <summary>How agents work on a request together: who holds each task, what is owed to whom, and what follows from each change. All of it is a
/// function of the record. It sends nothing, waits for nothing and reads no clock (BannedSymbols.Team.txt); Daoris.Work.Service commits what is
/// decided here and carries it out.</summary>
public sealed partial class Team
{
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;
    readonly Dictionary<string, Dispatch> jobs;

    public Board Board { get; }
    /// <summary>Where each repository is, as registered, and what depends on it.</summary>
    internal RepositoryMap Map { get; }

    public Team() => (Board, Map, jobs) = (new(), new(), []);
    Team(Team from) => (Board, Map, jobs) = (new(from.Board), from.Map, new(from.jobs));

    // Every role is given status by default, so its declaration is Configuration's built-in.
    public static IReadOnlyDictionary<string, Door> Doors => field ??=
        SettingsFile.ReadDoors(typeof(Team), new(Member)).Add("status", Profile.BuiltInDoors["status"]);

    /// <summary>What a request is held to. An agent gives a reason for what it learned, since its experience is weighed by it. The person owes nobody one for
    /// how their own work is done.</summary>
    public static Door Asked(string name, bool byPerson) => byPerson && name == "learn" ? Told : Doors[name];
    static Door Told
    {
        get
        {
            if (field is not null) return field;
            var input = JsonObject.Create(Doors["learn"].Input!.Value)!;
            input.Remove("required");
            return field = Doors["learn"] with { Input = JsonSerializer.SerializeToElement(input) };
        }
    }

    /// <summary>The copy a task holds and the calls Work still owes for it.</summary>
    internal Dispatch? Job(string id) => jobs.GetValueOrDefault(id);

    /// <summary>One fact of the record, in its order. A late fact about an ended claim changes nothing.</summary>
    public Board.Step Take(Stored row, SessionFact? said = null)
    {
        var step = Board.Take(row, said);
        if (said is null && row.Message.Kind != Learned && step.Task is { } task) Follow(task, row.Message, row.Seq);
        return step;
    }

    // A change that is not on the record yet stands at the time of the newest fact.
    BoardItem Fold(Message change, long version)
    {
        var task = Board.Fold(change, version);
        Follow(task, change, version);
        return task;
    }

    void Follow(BoardItem task, Message change, long version)
    {
        if (Board.OwedFacts.Contains(change.Kind) || task.Version == version)
            jobs[task.Id] = change.Kind == WorkProtocol.Opened ? new() : jobs[task.Id].After(task, change, version, Board);
    }

    /// <summary>These changes with everything that follows from them. <paramref name="sent"/> tells whether an owed call has gone out.</summary>
    public Plan Following(IEnumerable<Message> changes, Func<long, bool> sent) => new(this, changes, sent);

    /// <summary>One commit, and the board as it stands once that is on the record. Each change is folded into a copy before what follows from it is
    /// worked out, so changes that meet see each other: a task goes on once for everything that came back together.</summary>
    public sealed class Plan
    {
        readonly Team team;
        readonly Func<long, bool> sent;
        // What is decided here is decided from the record up to this.
        readonly long through;
        readonly List<Message> messages = [];
        readonly List<string> touched = [];

        public IReadOnlyList<Message> Messages => messages;
        public Board Board => team.Board;

        internal Plan(Team from, IEnumerable<Message> changes, Func<long, bool> sent)
        {
            (team, this.sent, through) = (new(from), sent, from.Board.Latest);
            foreach (var change in changes) Apply(change);
            for (var at = 0; at < touched.Count; at++) GoOn(Board[touched[at]]);
        }

        void Apply(Message change)
        {
            if (change.Kind is Offered or Checking) change = change with { Attrs = change.Attrs.With(Board.Through, through) };
            messages.Add(change);
            // A lesson is the place's, not a change of the task it came from.
            if (change.Kind == Learned) return;
            var before = Board.Find(change.Subject);
            var waiters = before is { Settled: false } ? Board.Waiters(change.Subject) : [];
            var task = team.Fold(change, Board.Latest + 1);
            if (!touched.Contains(task.Id)) touched.Add(task.Id);
            // The start may have won the race with a stop.
            if (change.Kind == Claimed && task.LettingGo) Apply(Offer(task.Id, change.Body));
            else if (change.Kind == Noted) Steered(before!, task, change.Re);
            else if (change is { Kind: Changed or Returning, Body: "abandoned" }) Withdraw(task, change.Re);
            if (before is { Settled: false } && task.Settled)
            {
                foreach (var waiter in waiters) Tell(waiter, task, change.Re);
                // A part the conversation stopped itself is no news there.
                if (task is { Conversation: not null, Dropped: false }) Apply(team.Home(task) with { Re = change.Re });
            }
            else if (team.Rest(Board[task.Id]) is { } end) Apply(end with { Re = change.Re });
        }

        void Steered(BoardItem before, BoardItem task, long? re)
        {
            var note = task.Notes[0];
            if (note.Action is "stop" or Accepting) Withdraw(task, re);
            // What was accepted is the result: its room goes back as after a pass.
            if (note.Action == Accepting)
            {
                Apply((team.jobs[task.Id].Copy is null ? new Message(Changed, task.Id) : new(Returning, task.Id)) with { Re = re, Body = "done" });
                return;
            }
            // A check has what these words end or change, and lets go first: at once if it was never given the submission.
            if (task.Status == "checking" && (note.Stops && !before.Stopping || task.Redirecting && !before.Redirecting))
                Apply(team.LetGo(task, sent));
            // What a reader is judging by has changed, and what was written has not.
            else if (note.Added && team.Reread(task, sent) is { } again) Apply(again with { Re = again.Re ?? (again.Kind == Checking ? null : re) });
            if (task.Holder is not { } holder) return;
            if (note.LetsGo) Apply(Offer(task.Id, holder));
            // Runtime ends a root's helpers on a stop. Words reach just their addressee, so each helper at work is given them too.
            else if (note.Directs && !task.Stopping)
                foreach (var helper in Board.Helpers(holder)) Apply(Offer(task.Id, helper, new([Grounds.Live(note)]), note.Author));
        }

        // Nobody is left to use what the parts of an ended task would bring, so each is stopped too and passes that on to its own.
        void Withdraw(BoardItem task, long? re)
        {
            foreach (var part in task.Children.Select(c => Board[c]).Where(p => p is { Settled: false, Dropped: false, ReturnTo: null }))
                Apply(Noting(part.Id, new(Author, Gone, "stop")) with { Re = re });
        }

        // Whoever waited hears what came back. A part that was to start with this answer cannot, so it comes back unstarted and its own waiters
        // hear in turn.
        void Tell(BoardItem waiter, BoardItem ended, long? re)
        {
            Apply(Noting(waiter.Id, Grounds.Reply(ended, waiter)) with { Re = re });
            if (waiter.Held is not null && ended.Status != "done") Apply(new(Changed, waiter.Id) { Re = re, Body = "abandoned" });
        }

        // A session at work is told what it cannot wait for. With none, the next one starts for the reason that is due.
        void GoOn(BoardItem task)
        {
            if (task.Paused || task.Stopping) return;
            if (task.Holder is { } holder)
            {
                if (task.Due is null) foreach (var news in team.News(task, holder)) Apply(news);
            }
            else if (task.Due is { } cause && (task.Status is not ("staffing" or "returning" or "checking") || task.Plain && task.Status == "checking"))
                Apply(new(Staffing, task.Id) { Text = cause });
        }
    }

    const string Gone = "The request this part was handed out for has ended, so it was stopped too.";

    internal static Message Noting(string task, Note note) => new(Noted, task) { Body = JsonSerializer.Serialize(note, Wire) };

    internal static Message Offer(string task, string session, Grounds? words = null, string? author = null, bool next = false)
    {
        var attrs = author is null ? Attrs.None : Attrs.None.With("author", author);
        if (next) attrs = attrs.With("delivery", "next");
        return new(Offered, task) { Body = session, Text = words?.Text, Attrs = words?.Files is { } files ? attrs.With(FilesAttr, files) : attrs };
    }

    // What became, since the session at work was last told, of acts begun before it. That one of them is unknown it was told as it started.
    TaskAct[] Late(BoardItem task, string holder)
    {
        var told = jobs[task.Id].Told;
        return [.. task.Acts.Where(a => a.Writer != holder && a.Settled > told && (a.Receipt != Receipt.Unknown || a.Begun > told))];
    }

    /// <summary>What the session at work is told as soon as the record has it: the result of an act begun before it, so that it does not do it again, and
    /// what the person corrected of what it was given.</summary>
    internal Message[] Resulted(BoardItem task) => task is { Holder: { } holder, Paused: false, Stopping: false, Due: null }
        && (Late(task, holder).Length > 0 || Untold(task, holder).Length > 0) ? News(task, holder) : [];

    // What the session at work has not been told and cannot wait for: words added to its request, a return without an answer, the last of what it
    // waited for, what became of an act begun before it, or what the person corrected of what it was given. The other answers since then go with it, and what is still out. Added words and what
    // became of an act reach a turn under way; what only came back waits for the next, so an agent about to hand back is not handed a pile it did
    // not wait for.
    Message[] News(BoardItem task, string holder)
    {
        var fresh = task.Notes.TakeWhile(n => n.At > jobs[task.Id].Told).Reverse().ToArray();
        // What the person said in this session it has heard there.
        var added = fresh.Where(n => n.Directs && n.Session is null).ToArray();
        var returns = fresh.Where(n => Grounds.Newest(task, n)).ToArray();
        var (late, since) = (Late(task, holder), Untold(task, holder));
        if (added.Length == 0 && late.Length == 0 && since.Length == 0 && !returns.Any(n => n.Action == Unanswered) && (returns.Length == 0 || !task.WaitingFor.IsEmpty)) return [];
        // A part that brought no answer still did what the record says it did.
        var left = returns.Where(n => n.Action == Unanswered).Select(n => Board.Find(n.Task!)).OfType<BoardItem>().Where(p => p.Parent == task.Id).SelectMany(Board.LeftBy);
        var opening = returns.Length > 0 ? task.WaitingFor.IsEmpty ? "Everything you waited for has come back. Continue the request with it." : "This came back while the rest is still out."
            : late.Length > 0 ? "The record now says what became of something begun before you started." : null;
        Statement[] changed = [.. Grounds.Corrected(since, task, Board, since.SelectMany(c => c.Answers).Any(id => Board.Leads(holder, Board[id])))];
        // Its helpers have their words from it, and go by them just as it does.
        Correction[] theirs = [.. since.Where(c => !c.Here && (c.Was is not null || !c.Files.IsEmpty)).Select(c => c with { Answers = [] })];
        Message[] helpers = theirs.Length == 0 ? [] : [.. Board.Helpers(holder).Select(helper => Offer(task.Id, helper, new([.. Grounds.Corrected(theirs, task, Board, false)])))];
        Statement[] back = [.. changed, .. opening is null ? new Statement[0] : [new((changed.Length > 0 ? "\n\n" : "") + opening)], .. returns.Select(n => Grounds.Back(task, n)),
            .. Grounds.Acts(task, [.. late.Select(a => (task, a)), .. left]),
            .. (added.Length > 0 || returns.Length > 0) && Grounds.StillOut(task, Board) is { Length: > 0 } rest ? new Statement[] { new(rest) } : []];
        if (added.Length == 0) return [Offer(task.Id, holder, new([.. back]), next: late.Length == 0 && theirs.Length == 0), .. helpers];
        // One author's words in a row are said at once, under that name. What Work has to add follows the last of them.
        var said = new List<(string Author, Grounds Words)>();
        foreach (var note in added)
            if (said is [.., var (author, words)] && author == note.Author) said[^1] = (author, words.Then([new(Grounds.Apart), Grounds.Live(note)]));
            else said.Add((note.Author, new([Grounds.Live(note)])));
        if (back.Length > 0) said[^1] = said[^1] with { Words = said[^1].Words.Then([.. opening is null && changed.Length == 0 ? [] : new Statement[] { new(Grounds.Apart) }, .. back]) };
        return [.. said.Select(s => Offer(task.Id, holder, s.Words, s.Author)), .. helpers];
    }

    /// <summary>What a conversation is told as one of its parts comes back. It goes on meanwhile, so each is told as it comes, after the turn under
    /// way, with what is still out. What someone else handed out there it has never heard, so that goes with the answer.</summary>
    Message Home(BoardItem part)
    {
        var (conversation, reply) = (part.Conversation!, Grounds.Reply(part, null));
        var rest = Grounds.Out(Board.HandedOutBy(conversation).Where(Board.Awaited));
        return Offer(part.Id, conversation, new([
            new("Work handed out from this conversation has come back. Tell the person what it means for what they asked, or go on with it yourself."),
            .. SessionOf(part.From ?? "") == conversation ? [] : new[] { Grounds.Under($"Handed out here by {part.From}", part.Request, new("request", part.From ?? Author, part.Id)) },
            Grounds.Under(reply.Author, reply.Text, new(reply.Action!, reply.Session is { } run ? SessionPrefix + run : reply.Author, part.Id), reply.Files),
            .. reply.Action == Unanswered ? Grounds.Acts(part, Board.LeftBy(part)) : [],
            new($"\n\nTo have it go on, with an answer it asked for or a correction, call redirect with task {part.Id}, if you have the tool. Otherwise tell the person, who can change the task."
                + (rest.Length == 0 ? "" : $"\n\n[Still out]\n{rest}\nEach comes back here by itself.")),
        ]), next: true);
    }

    // What the person has corrected since whoever has this in hand was given it.
    Correction[] Untold(BoardItem task, string? to) => task.Corrections.IsEmpty ? []
        : Correction.Told(task.Corrections.Where(c => c.At > jobs[task.Id].Followed), to);

    /// <summary>What was handed back went by something the person has corrected since. A check of it lets go and its writer goes on from what stands now, as
    /// after any change. A conversation that already has the answer is told. What waits for the person, or is over, is left as it is.</summary>
    Message[] Overtaken(BoardItem task, Func<long, bool> sent)
    {
        if (task.Paused || task.Stopping || task.Due is not null || Untold(task, jobs[task.Id].Builder) is not { Length: > 0 } since) return [];
        if (task.Status == "checking" && (task.Plain || task.Delivery is null)) return [task.Plain ? new(Staffing, task.Id) { Text = "redirect" } : LetGo(task, sent)];
        if (task is not { Answered: true, Conversation: { } conversation }) return [];
        Correction[] heard = [.. since.Select(c => c with { Here = true, Answers = c.Answers.Insert(0, task.Id) })];
        return [Offer(task.Id, conversation, new([.. Grounds.Corrected(heard, task, Board, leads: true)]), next: true)];
    }

    // A check that has what no longer stands lets go first: at once if it was never given the submission.
    Message LetGo(BoardItem task, Func<long, bool> sent) => new(DeliveryProtocol.Cancelled, task.Id)
        { Re = task.Claim, Text = jobs[task.Id].Owed is [var call] && !sent(call.Id) ? "unsent" : null };

    /// <summary>Words the person adds while a result is read are part of what it is read against, so its reader starts again with them and the same
    /// result. Its writer goes on only if that reader then sends it back. Programs do not read the request, so a check made of them alone goes on, and
    /// one whose submission has not gone out yet goes out with the words in it.</summary>
    Message? Reread(BoardItem task, Func<long, bool> sent)
    {
        if (task is not { Status: "checking", Delivery: null, Paused: false, Stopping: false, Due: null, Rereading: false }) return null;
        if (task.Plain) return task.Part ? null : Submitted(task, jobs[task.Id].Builder!) with { Re = null };
        if (task.Pin is not null && !task.Requirements.Any(r => r.Check.Role is not null) || jobs[task.Id].Owed is [var call] && !sent(call.Id)) return null;
        return new(DeliveryProtocol.Cancelled, task.Id) { Re = task.Claim, Text = Board.Reread };
    }

    // A stopped task with nobody left on it gives back what it holds: a part goes back to its lead, plain work gives up its room, and so does a
    // checkout no writer has used. A project's used checkout stays for whoever claims the task.
    Message? Rest(BoardItem task) =>
        task is not { Stopping: true, Paused: false, Holder: null, Settling: false, Status: "ready" or "waiting" or "readyToLand" or "person" } ? null
        : task.Part ? Back(task)
        : jobs[task.Id] is { Copy: not null } job && (task.Plain || job.Fresh) ? new(Returning, task.Id) { Body = "ready" } : null;

    // A part that cannot answer goes back to its lead, with the branch that keeps its commits, rather than wait for someone to start it again.
    internal Message Back(BoardItem part) => jobs[part.Id].Copy is { } copy
        ? new(Returning, part.Id) { Body = "abandoned", Text = copy.Branch } : new(Changed, part.Id) { Body = "abandoned" };

    // A handover commits this room to another attempt. A failed start must not return it as an abandoned part.
    static bool HandedOver(BoardItem task) => task.Notes.Any(n => n.Action == Reassigned);

    /// <summary>What a start that will not happen leads to. A pause, a stop, what is still out and what is due keep the task and its space for
    /// what comes next. Otherwise a part goes back to its lead, and a space no writer has used goes back with it; a project's used checkout stays.</summary>
    internal Message[] Unstarted(BoardItem task, string? why = null)
    {
        var (released, job) = (new Message(Released, task.Id) { Text = why }, jobs[task.Id]);
        return task.Paused || task.Stopping || !task.WaitingFor.IsEmpty || task.Due is not null || HandedOver(task) ? [released]
            : task.Part ? [released, Back(task)]
            : why is null && job.Copy is not null && (task.Plain || job.Fresh) ? [released, new(Returning, task.Id) { Body = "ready" }]
            : [released];
    }

    /// <summary>How a task's writer ended: the close Runtime recorded, where it closed by itself, and what its session was allowed and read.</summary>
    internal sealed record WriterEnd(string Session, SessionFact.Closed? Close, bool ReviseOnce = false, Retrospective? Review = null);

    // A writer goes on in its own session when Daoris opens again. One that only reads, as in a retrospective, cannot: Runtime ends its lease,
    // and that close is the proof it is gone. The next one starts by itself in the same checkout with the same request, a bounded number of
    // times in a row: each restart is on the task, and a further loss waits for the person saying where the work is.
    // A stop or pause the person gave first still holds (the task is stopping).
    const string LostWriter = "The writer was lost when Daoris restarted. It starts again with the same request.";
    const string LostAgain = "The writer was lost when Daoris restarted again, so it was not started another time.";
    const int LostWriters = 2;
    const string Kept = " Any commits stay in the task's checkout. Staff the task again to submit them.";
    const string Unsubmitted = "The writer's session ended without calling hand_back, so nothing was submitted." + Kept;

    /// <summary>What the end of the session holding a task leads to.</summary>
    internal Message[] Ended(BoardItem task, WriterEnd end)
    {
        var id = task.Id;
        // Only the holder's successful hand_back supplies words, a result or a reason.
        var (back, words) = (end.Close is { Failed: null }, end.Close is { Failed: null, Result: { } result } && !string.IsNullOrWhiteSpace(result) ? result : null);
        var files = end.Close is { Failed: null, Files: { Count: > 0 } named } ? named : null;
        // It ended before it could be told of a correction. Words on record that nobody read are the next writer's reason to start.
        var missed = !task.Stopping && Untold(task, end.Session).Length > 0 ? News(task, end.Session) : [];
        var goesOn = !task.WaitingFor.IsEmpty || Board.Unread(end.Session) || task.Due is not null || missed.Length > 0;
        Message[] Said(string? action) => words is null && files is null ? []
            : [Noting(id, new(SessionPrefix + end.Session, words + Grounds.Handed(files), action) { Files = files })];
        Message[] Failed(string why) => [.. missed, new(Released, id) { Text = why },
            // What it handed out, or was told and never read, still gives the next writer something to go on with.
            .. task.Part && !goesOn && !HandedOver(task) ? new[] { Back(task) } : []];

        if (task.Status == "abandoned") return [.. Said(null), new(Returning, id) { Body = task.Status, Text = jobs[id].Copy?.Branch }];
        if (task.Stopping) return [new(Released, id)];
        // It was let go for somebody else. What it handed back meanwhile is what it leaves them.
        if (task.Due == Reassigned) return [.. Said(Yielded), new(Released, id)];
        if (!back)
            // Only Runtime's own end of the lease at restart is a loss; a writer that failed before Daoris stopped keeps its failure.
            return end.Close?.Failed != LeaseEnded
                    ? Failed(task.Plain || task.Part ? end.Close?.Failed ?? "The agent stopped before returning a result." : Unsubmitted)
                : task.Replacements < LostWriters
                    ? [Noting(id, new(Author, LostWriter)), new(Staffing, id) { Text = "resume", Body = end.Session }]
                : Failed(LostAgain + (task.Plain || task.Part ? "" : Kept));
        // It stopped to wait, or never read the last words sent to it. The space stays with the task, and what it said goes to whoever goes on.
        if (goesOn) return [.. Said(Yielded), .. missed, new(Released, id)];
        if (task.Retrospective is not null)
            return end.Review is not { ReadAt: not null }
                    ? Failed("The retrospective called hand_back before reading its source through record, so nothing was handed off. Staff it again.")
                : words is null ? Failed("The retrospective called hand_back without a proposal, so nothing was handed off. Report abandoned when there is no change.")
                : HandOff(task, words);
        if (task.Plain && words is null && files is null) return Failed("The writer called hand_back without a result, so nothing was read. Staff it again.");
        // Record the grant with this draft. History and the live board must make the same decision. A project's writer may have been asked something
        // that needs no change there, so its words are kept too: they are then the whole result (note 209).
        var draft = Submitted(task, end.Session) with { Text = end.Close!.Result ?? "" };
        if (files is not null) draft = draft with { Attrs = draft.Attrs.With("files", JsonSerializer.Serialize(files, Wire)) };
        if (task.Plain && end.ReviseOnce) draft = draft with { Attrs = draft.Attrs.With("reviseOnce", "true") };
        // An answer, and the commits of a part within its lead's line, go straight back: the whole is read or checked once, there.
        return task.Part && (task.Plain || task.Within) ? [draft, new(Returning, id) { Body = "done", Text = jobs[id].Copy?.Branch }] : [draft];
    }

    /// <summary>What a check's outcome leads to, a correction of what it checks, or the end of the last helper on a stopped task.</summary>
    internal Message[] Decided(BoardItem task, Func<long, bool> sent)
    {
        if (Overtaken(task, sent) is { Length: > 0 } again) return again;
        var id = task.Id;
        if (task.Status != "checking" || task.Delivery is not { } outcome) return Rest(task) is { } end ? [end] : [];
        return [outcome switch
        {
            // Words given meanwhile start the next writer from what landed, once this checkout is back.
            "landed" when task.Landings.FirstOrDefault()?.State == "landed" => new(Returning, id) { Body = "done" },
            "fix" or "revise" => new(Staffing, id) { Text = outcome },
            "redirected" => new(Staffing, id) { Text = "redirect" },
            "reread" => Submitted(task, jobs[id].Builder!) with { Re = null },
            // The repository needed no change, so there is nothing to check or land and what the writer handed back is the result. Without words
            // or files nothing came back at all.
            "unchanged" when task.Draft is { Empty: false } => new(Returning, id) { Body = "done" },
            "readyToLand" or "person" => new(Changed, id) { Body = outcome },
            "done" when task.Plain => new(Returning, id) { Body = "done" },
            // A pause keeps the space for the resume.
            "stopped" when !task.Paused && task.Part => Back(task),
            "stopped" when !task.Paused && task.Plain => new(Returning, id) { Body = "ready" },
            // When the site cannot check this submission, give the reason back to its lead. Copies keeps the unlanded branch.
            "blocked" or "stale" or "unchanged" when task.Part => Back(task),
            "unchanged" => new(Released, id) { Text = "The writer changed nothing and handed back no answer. Staff the task again." },
            // Nobody waits for a request here but the person, so it is theirs, with the reason, in the checkout it was submitted from.
            "blocked" or "stale" => new(Changed, id) { Body = "person" },
            _ => new(Released, id),
        }];
    }

    /// <summary>A task handed to its check under the session that built it, with what its change may touch.</summary>
    internal Message Submitted(BoardItem task, string builder)
    {
        task = WithDependencies(task);
        return new(Checking, task.Id)
        {
            Re = task.Claim, Body = builder,
            Attrs = Attrs.None.With("affected", Value.List(task.Affected)).With("coverage", JsonSerializer.Serialize(task.Coverage, Wire)),
        };
    }

    internal BoardItem WithDependencies(BoardItem item)
    {
        if (item.Plain || item.Unmade) return item;
        var report = Map.Impact(item.Repository, item.Workspace, Grounds.Assignment(item).Text);
        return item with { Affected = report?.Affected ?? [item.Repository],
            Coverage = report is null ? default : new(report.Coverage.Analysed, report.Coverage.Failure) };
    }

    /// <summary>What puts a request on the board, with what its change may touch, read from the request as the board will hold it.</summary>
    internal Message Opening(string id, BoardItem item, string? author = null)
    {
        var asked = WithDependencies(Board.Asking(item, author));
        return new(WorkProtocol.Opened, id) { Body = JsonSerializer.Serialize(item with { Affected = asked.Affected, Coverage = asked.Coverage }, Wire) };
    }
}

/// <summary>A request the rules do not allow, with the reason its sender reads.</summary>
sealed class Refusal(string reason, string? code = null) : Exception(reason)
{
    public string? Code => code;
}
