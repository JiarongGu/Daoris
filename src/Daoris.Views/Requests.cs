using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Views;

/// <summary>What the person is following: each request with the conversations that work on it, and each conversation that belongs to none.
/// The board says what a task is and the runtime what a session does. This joins the two, so one request stays one entry however many agents
/// take it up.</summary>
sealed class Requests(Board board, IReadOnlyDictionary<string, SessionHeader> sessions, OpenCards cards, Action<SessionHeader> changed)
{
    sealed class Request(Story story)
    {
        public readonly Story Story = story;
        public readonly List<SessionHeader> Sessions = [];
        public EntryNavigation Navigation = new();
        public Standing? Told;
        public DateTimeOffset At;
    }

    readonly Dictionary<string, Request> requests = [];
    readonly Dictionary<string, List<SessionHeader>> early = [];
    // What a conversation handed out itself. A part of a task is told in the story of that task.
    readonly Dictionary<string, HandedAt> handed = [];
    readonly LinkedList<string> recent = [];
    readonly Dictionary<string, LinkedListNode<string>> links = [];
    string[]? order;

    public int Count => requests.Count;
    /// <summary>The entries of the list, the most recently active first.</summary>
    public IReadOnlyList<string> Order => order ??= [.. recent];

    void Touch(string entry)
    {
        if (!links.TryGetValue(entry, out var link)) links[entry] = link = new(entry);
        else if (recent.First == link) return;
        else recent.Remove(link);
        recent.AddFirst(link);
        order = null;
    }

    SessionHeader Top(SessionHeader session)
    {
        while (session.Start.Parent is { } parent && sessions.TryGetValue(parent.Session, out var writer)) session = writer;
        return session.Start.Circle is { } circle && sessions.TryGetValue(circle, out var chat) ? chat : session;
    }

    string Title(string task) => board[task].Title;

    // Work handed out from a conversation is reached through that conversation, as a part is through its request.
    SessionHeader? Conversation(BoardItem task) => board.ConversationOf(task) is { } from && sessions.TryGetValue(from, out var session) ? Top(session) : null;

    string EntryOf(BoardItem task) => Conversation(task) is not { } talk ? $"task/{board.Root(task).Id}"
        : talk.Task is { } joined ? $"task/{board.Root(board[joined]).Id}" : $"session/{talk.Id}";

    // A direct conversation that takes up a task leaves the list for it, and brings the helpers it had.
    void Join(SessionHeader session, BoardItem task)
    {
        if (session.Task == task.Id) return;
        if (session.Task is { } former) requests[former].Sessions.Remove(session);
        if (links.Remove($"session/{session.Id}", out var link))
        {
            recent.Remove(link);
            order = null;
        }
        session.Join(task.Id, task.Title, task.InPlace ? task.Folder : null);
        requests[task.Id].Sessions.Add(session);
        changed(session);
        foreach (var helper in sessions.Values.Where(s => s.Start.Parent?.Session == session.Id).ToArray()) Join(helper, task);
    }

    /// <summary>A conversation begins, on the task its start names, beside the writer it helps, or on its own.</summary>
    public void Start(SessionHeader session)
    {
        if (session.Start.Parent is { } parent && sessions.TryGetValue(parent.Session, out var writer))
        {
            if (writer.Task is { } task) Join(session, board[task]);
            else
            {
                var top = Top(writer);
                top.Help(session);
                changed(top);
            }
        }
        else if (session.Start.Circle is { } circle && sessions.TryGetValue(circle, out var chat))
        {
            chat.Seat(session);
            changed(chat);
        }
        else if (session.Start.Task is { } key)
        {
            if (requests.ContainsKey(key)) Join(session, board[key]);
            else if (early.TryGetValue(key, out var waiting)) waiting.Add(session);
            else early[key] = [session];
        }
    }

    public void Observe(Stored fact, BoardItem? before, BoardItem task, long pos)
    {
        if (!requests.TryGetValue(task.Id, out var request))
        {
            requests[task.Id] = request = new(new($"task/{task.Id}", sessions));
            if (early.Remove(task.Id, out var waiting)) waiting.ForEach(s => Join(s, task));
            if (task.Parent is null && board.ConversationOf(task) is { } from && sessions.TryGetValue(from, out var asking)) handed[task.Id] = new(asking.LastLine);
        }
        else if (!task.Settled && handed.TryGetValue(task.Id, out var told)) handed[task.Id] = told with { Back = null };
        if (task.Holder is { } writer && sessions.TryGetValue(writer, out var holder)) Join(holder, task);
        if (fact.Message.Kind == Daoris.Runtime.Protocol.RuntimeProtocol.Learned) request.Story.Learned(board.Lessons[^1], fact, pos);
        else if (TaskHistory.Read(fact, before, task) is { } change)
        {
            request.Story.Tell(change, before, task, pos, fact.Message.Re);
            if (task.Parent is { } parent) requests[parent].Story.Part(change, before, task, pos, fact.Message.Re);
        }
        Moved(task, pos, fact.At);
    }

    public void Observe(Observation read, SessionHeader session)
    {
        // Keep the list still as an agent streams text or reports progress within a turn.
        var raises = EntryNavigation.News(read.Fact) || read.Fact is SessionFact.Requested or SessionFact.TurnStarted or
            SessionFact.Entered { Entry.Kind: Entry.Message };
        if (session.Task is not { } task)
        {
            if (raises) Touch(Top(session) is { Task: { } joined } ? EntryOf(board[joined]) : $"session/{Top(session).Id}");
        }
        else
        {
            requests[task].Story.Tell(read, session);
            if (EntryNavigation.News(read.Fact) || read.Fact is SessionFact.Became) Moved(board[task], read.Pos, read.At);
            else if (raises) Touch(EntryOf(board[task]));
        }
    }

    /// <summary>A line of the conversation that handed it out brought back what this task has come to.</summary>
    public void Returned(string task, string line)
    {
        if (handed.TryGetValue(task, out var told)) handed[task] = told with { Back = line };
    }

    /// <summary>The lines that tell of a part where it was handed out.</summary>
    public HandedAt? HandedAt(BoardItem task) => task.Parent is { } parent ? requests[parent].Story.HandedAt(task.Id) : handed.GetValueOrDefault(task.Id);

    /// <summary>What the record now says of an act of this task's writers.</summary>
    public void Acted(BoardItem task, Observation read) => requests[task.Id].Story.Proven(task, read);

    // A request is new when it comes to need the person or comes to an end. The person's own pause or stop is no news to them.
    void Moved(BoardItem task, long pos, DateTimeOffset at)
    {
        var root = board.Root(task);
        Touch(EntryOf(root));
        var (request, stand) = (requests[root.Id], Stand(root));
        var news = stand.Signal is Signal.You or Signal.Ok or Signal.Fail && !stand.Same(request.Told);
        request.Navigation = request.Navigation.Observe(pos, news);
        request.Told = stand;
        requests[task.Id].At = at;
        // A conversation that goes on tells of it itself. One that has stopped or is over says nothing, so its entry shows there is something new.
        if (news && Conversation(root) is { Current: { State: SessionState.Stopped or SessionState.Done or SessionState.Failed } } silent)
        {
            silent.News(pos);
            changed(silent);
        }
    }

    /// <summary>Puts what a conversation handed out beside it: the parts, whether any is still out, and one that waits for the person, which speaks
    /// for the conversation in the list as a part does for its request. So does a colleague or helper it started, who has no entry there. True where
    /// that changed its row.</summary>
    public bool Follow(SessionHeader session)
    {
        var parts = HandedOutIn(session);
        var started = session.Helpers;
        return (parts.Count > 0 || started.Count > 0 || session.HasHandedOut) &&
            session.HandOut([.. parts.Select(p => $"task/{p.Id}")], [.. parts.SelectMany(Sessions)], parts.Any(Board.Awaited),
                parts.Where(Board.Awaited).Select(Stand).FirstOrDefault(s => s.Section == SessionSection.NeedsYou) ?? Standing.Asking(started));
    }

    // What anyone in a chat handed out comes back to that one, and the person finds it all beside the chat.
    IReadOnlyList<BoardItem> HandedOutIn(SessionHeader session) => session.Members is { Count: > 1 } members ? [.. members.SelectMany(board.HandedOutBy)] : board.HandedOutBy(session.Id);

    /// <summary>Everything handed out from a conversation, each with what it handed on.</summary>
    public IEnumerable<string> HandedOut(SessionHeader session) => HandedOutIn(session).SelectMany(Down);

    IEnumerable<string> Down(BoardItem item) => board.Walk(item).Select(part => $"task/{part.Id}");

    /// <summary>A permission that was answered or ended belongs to the request whose agent asked for it.</summary>
    public bool Decided(string? session, long receipt) => session is not null && sessions.GetValueOrDefault(session)?.Task is { } task
        && requests[task].Story.Decided(receipt);

    public bool Edit(string task, NavigationEdit edit, long pos)
    {
        if (Navigation(task) is not { } navigation) return false;
        requests[task].Navigation = navigation.Apply(edit, pos);
        return true;
    }

    /// <summary>Only a whole request is an entry of the list. A part is reached through it.</summary>
    public EntryNavigation? Navigation(string task) =>
        requests.TryGetValue(task, out var request) && board[task] is { Parent: null } root && Conversation(root) is null ? request.Navigation : null;

    Runtime.Standing? At(string session) => Runtime.Standing.Of(session, id => sessions.GetValueOrDefault(id)?.Current, cards);

    // A part that stands still is in the hands of its writer and then its lead (note 77). Once none of them has it any more, it is the person's.
    Standing Own(BoardItem task)
    {
        var own = Standing.Of(task, requests[task.Id].Sessions, Title);
        if (task.RetryAt is { } retry) own = own with { RetryAt = retry };
        return own.Section == SessionSection.Active && task is { Part: true, Dropped: false, Holder: { } holder }
            && board.StandingOf(task, At) is { Stalled: true, With: null } && sessions.TryGetValue(holder, out var writer)
            ? Standing.Stuck(task, writer) : own;
    }

    /// <summary>Where a task stands: by itself, unless a part it handed out waits for the person, which then speaks for the whole.</summary>
    public Standing Stand(BoardItem task)
    {
        var own = Own(task);
        if (own.Section != SessionSection.Active) return own;
        foreach (var child in task.Children)
            if (Stand(board[child]) is { Section: SessionSection.NeedsYou } waiting) return waiting;
        return own;
    }

    /// <summary>Everything that waits for the person, the oldest wait first: each conversation that asked and each task to decide.
    /// A live card is its own item beside these.</summary>
    public IReadOnlyList<string> Attention => [.. sessions.Values.Where(s => s.Asks).OrderBy(s => s.At).Select(s => (s.At, Row: $"session/{(s.Start.Circle is null ? s : Top(s)).Id}")).DistinctBy(s => s.Row)
        .Concat(requests.Where(r => Own(board[r.Key]).Target?.StartsWith("task/", StringComparison.Ordinal) == true).Select(r => (r.Value.At, Row: $"task/{r.Key}")))
        .OrderBy(w => w.At).Select(w => w.Row)];

    public IReadOnlyList<string> Sessions(BoardItem task) => [.. board.Walk(task).SelectMany(part => requests[part.Id].Sessions).OrderBy(s => s.Since).Select(s => $"session/{s.Id}")];

    /// <summary>Words on a request answer the agent of its own that waits for them. Otherwise they change it, while it can still change.</summary>
    public Talk? Talk(BoardItem task)
    {
        if (Own(task).Target is { } target && target.StartsWith("session/", StringComparison.Ordinal)
            && sessions[target["session/".Length..]].Row.Acts.Contains("send")) return new(target, "send");
        return board.Choices(task).Any(c => c is { Action: "redirect", Single: true }) ? new($"task/{task.Id}", "redirect") : null;
    }

    public Story Story(string task) => requests[task].Story;

    /// <summary>The whole request a task belongs to, from its root down.</summary>
    public IEnumerable<string> Tree(string task) => Down(board.Root(board[task]));
}
