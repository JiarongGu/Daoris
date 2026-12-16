using Daoris.Admission;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;

namespace Daoris.Views;

/// <summary>A from-start watch. Row receives the same watch in replay and live order. CaughtUp marks the last
/// position covered by replay, even when no row of these kinds was at that position.</summary>
public sealed record RecordWatch(IEnumerable<string> Kinds, Action<Read> Row, Action<long> CaughtUp);

readonly record struct Observation(SessionFact Fact, long Pos, long Seq, long? Re, DateTimeOffset At);

/// <summary>Single-use for one window watch. After a reader fault or stop, replay into a
/// fresh service. A snapshot sees a whole step, including both sessions when a helper starts.</summary>
public sealed class ViewService
{
    readonly Lock gate = new();
    readonly TaskCompletionSource<long> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public delegate IEnumerable<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through);
    readonly Broadcasts record;
    readonly Dictionary<string, SessionHeader> headers = [];
    readonly Dictionary<string, RoomWait> waiting = [];
    readonly LinkedList<string> recent = [];
    readonly HashSet<SessionHeader> dirty = [];
    string[]? order;
    SessionRows? transcript;
    readonly PermissionReceipts receipts = new();
    readonly Board board = new();
    readonly Dictionary<string, Row> tasks = [];
    OpenRequest? shown;
    Dictionary<string, Row> sent = [];
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long position, painted, seq;
    DateTimeOffset at;

    public ViewService(Broadcasts record)
    {
        this.record = record;
        Watch = new([.. SessionFact.Watched, .. PermissionReceipts.Watched, .. Board.Watched], Apply, CaughtUp);
    }

    SessionRows Transcript(string id)
    {
        var rows = new SessionRows();
        foreach (var (pos, stored) in record(id, RuntimeProtocol.Requested, position))
        {
            if (!SessionFact.Watched.Contains(stored.Message.Kind)) continue;
            var fact = SessionFact.Read(stored.Message);
            if (fact.Session == id || fact is SessionFact.Requested start && start.Parent?.Session == id)
                rows.Apply(new(fact, pos, stored.Seq, stored.Message.Re, stored.At));
        }
        return rows;
    }

    public RecordWatch Watch { get; }
    public Task<long> Ready => ready.Task;

    // Recovery can ask for room before the watch reaches the session's request.
    public void Room(string session, RoomWait? reason)
    {
        lock (gate)
        {
            if (reason is null) waiting.Remove(session);
            else waiting[session] = reason;
            if (!headers.TryGetValue(session, out var header) || !header.RefreshRoom()) return;
            dirty.Add(header);
            if (shown is not null) changed.TrySetResult();
        }
    }

    void CaughtUp(long through)
    {
        lock (gate)
        {
            position = through;
            ready.SetResult(through);
        }
    }

    void Apply(Read read)
    {
        lock (gate)
        {
            if (read.Pos <= position) return;
            position = read.Pos;
            at = read.Message.At;
            if (Board.Watched.Contains(read.Message.Message.Kind))
            {
                ApplyTask(read.Message);
                if (shown?.Place == "home") changed.TrySetResult();
                return;
            }
            if (PermissionReceipts.Watched.Contains(read.Message.Message.Kind))
            {
                if (receipts.Fold(read) && shown is not null) changed.TrySetResult();
                return;
            }
            var fact = SessionFact.Read(read.Message.Message);
            var observation = new Observation(fact, position, read.Message.Seq, read.Message.Message.Re, at);
            void Update(string id)
            {
                if (!headers.TryGetValue(id, out var header))
                    headers[id] = header = new((SessionFact.Requested)fact, read.Message.At, waiting);
                header.Observe(observation);
                dirty.Add(header);
                if (recent.First != header.Link)
                {
                    if (header.Link.List != null) recent.Remove(header.Link);
                    recent.AddFirst(header.Link);
                    order = null;
                }
                if (shown?.Place == $"session/{id}")
                    transcript!.Apply(observation);
            }
            Update(fact.Session);
            if (fact is SessionFact.Requested { Parent: { } parent }) Update(parent.Session);
            if (shown is not null) changed.TrySetResult();
        }
    }

    void ApplyTask(Stored fact)
    {
        var task = board.Fold(fact.Message, fact.Seq);
        var id = $"task/{task.Id}";
        var prior = tasks.GetValueOrDefault(id);
        if (prior is null && task.Parent is { } parent)
        {
            var row = tasks[$"task/{parent}"];
            tasks[row.Id] = row with
            {
                Children = [.. board[parent].Children.Select(child => $"task/{child}")],
                Version = position, At = at, Evidence = new(fact.Seq, fact.Message.Re),
            };
        }
        string Name(string key) => $"{board[key].Title} (#{key})";
        tasks[id] = new(id, "task", position, new("views.board"), prior?.Since ?? at, at, new(fact.Seq, fact.Message.Re))
        {
            Children = prior?.Children ?? [],
            Text = Name(task.Id),
            State = new($"views.task.{task.Status}"),
            Detail = task.Holder is { } holder ? Words.Author(Entry.Message, RuntimeProtocol.SessionPrefix + holder) : null,
            Wait = task.WaitingFor.IsEmpty ? null : new("views.task.wait", new Dictionary<string, string>
                { ["tasks"] = string.Join(" · ", task.WaitingFor.Select(Name)) }),
            Task = new(task.Repository, task.Role, task.Brief,
                [.. task.Notes.Select(n => new BoardNote(Words.Author(Entry.Message, n.Author), n.Text,
                    n.Action is null ? null : new($"views.task.{n.Action}")))],
                task.After is { } after ? new("views.task.after", new Dictionary<string, string> { ["task"] = Name(after) }) : null,
                task.Commit, task.Requirements.IsEmpty ? null : [.. task.Requirements.Select(r =>
                    new BoardCheck(r.Check.Name, new($"views.check.{r.State}"), r.Reason is null || r.Output is null
                        ? r.Output ?? r.Reason : $"{r.Reason}\n{r.Output}", r.Check.Role, r.Check.Scope,
                        r.Review is { } review ? new(new($"views.review.{review.Verdict}"), review.Session,
                            review.Provider, review.Model, review.Effort, review.Family, review.Fallback, review.Findings) : null))],
                task.Landings.IsEmpty ? null : [.. task.Landings.Select(l =>
                    new BoardLanding(new($"views.land.{l.State}"), l.Line, l.Commit, l.Head, l.Tree, l.Paths, l.Reason))]),
        };
    }

    public SnapshotMsg Open(OpenRequest request)
    {
        lock (gate)
        {
            if (!Ready.IsCompletedSuccessfully) throw new InvalidOperationException("Window replay is still in progress.");
            if (shown?.Place != request.Place)
            {
                const string prefix = "session/";
                if (request.Place == "home") transcript = null;
                else if (request.Place.StartsWith(prefix, StringComparison.Ordinal) && headers.ContainsKey(request.Place[prefix.Length..]))
                    transcript = Transcript(request.Place[prefix.Length..]);
                else throw new ArgumentException("Unknown place.", nameof(request));
            }
            var rows = Compose(request);
            sent = rows.ToDictionary(r => r.Id);
            rows.AddRange(recent.Select(id => headers[id].Row));
            dirty.Clear();
            shown = request;
            painted = position;
            if (changed.Task.IsCompleted) changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return new(request.Place, ++seq, rows);
        }
    }

    /// <summary>After OPEN, stays ready until the next paint. Schedule a paint even if the signal
    /// arrived while the previous change was in transit.</summary>
    public Task Changed
    {
        get { lock (gate) return changed.Task; }
    }

    /// <summary>One CHANGE for the rows that differ since OPEN or the last paint. Folding continues
    /// at record speed. Only a paint or an open joins the current text fragments.</summary>
    public ChangeMsg? Paint()
    {
        lock (gate)
        {
            if (shown is null || !changed.Task.IsCompleted) return null;
            Dictionary<string, Row> next = [];
            List<Row> upsert = [.. dirty.Select(header => header.Row)];
            dirty.Clear();
            foreach (var row in Compose(shown))
            {
                // A row displaced by a fragment can re-enter the tail unchanged. Its new
                // appearance must outrank the removal, and keep that version until it changes.
                if (sent.TryGetValue(row.Id, out var prior) && row.Version <= prior.Version)
                    next.Add(row.Id, prior);
                else
                {
                    var update = prior is null && row.Version <= painted ? row with { Version = position } : row;
                    next.Add(row.Id, update);
                    upsert.Add(update);
                }
            }
            var remove = sent.Keys.Except(next.Keys).Select(id => new Gone(id, position)).ToList();
            sent = next;
            painted = position;
            changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return upsert.Count == 0 && remove.Count == 0 ? null : new(++seq, [.. upsert.OrderBy(r => r.Version)], remove);
        }
    }

    List<Row> Compose(OpenRequest request)
    {
        Row Group(string id, string kind, IReadOnlyList<string> children, Words? title = null, Words? detail = null)
        {
            var prior = sent.GetValueOrDefault(id);
            if (prior is not null && (prior.Children == children || prior.Children.SequenceEqual(children)) &&
                prior.Words.Args?.GetValueOrDefault("number") == title?.Args?.GetValueOrDefault("number")) return prior;
            return new(id, kind, position, title ?? new($"views.{kind}"), prior?.Since ?? at, at, new(0)) { Children = children, Detail = detail };
        }

        var page = $"place/{request.Place}";
        order ??= [.. recent.Select(id => $"session/{id}")];
        List<Row> rows = [Group("place/shell", "shell", ["sessions", page]), Group("sessions", "list", order)];
        var children = new List<string>();
        if (request.Place == "home")
        {
            if (order.Length > 0) children.Add(order[0]);
            if (tasks.Count > 0)
            {
                rows.Add(Group("board", "board", [.. board.Roots.Select(t => $"task/{t.Id}")], Words.Number("views.board", tasks.Count)));
                rows.AddRange(tasks.Values);
            }
        }
        else
        {
            var history = transcript!;
            var tail = Math.Max(1, request.Tail ?? 50);
            if (history.Count > tail)
            {
                var earlier = Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", history.Count - tail));
                rows.Add(earlier);
                children.Add(earlier.Id);
            }
            foreach (var row in history.Tail(tail))
            {
                children.Add(row.Id);
                rows.Add(row);
            }
        }
        var home = request.Place == "home";
        rows.AddRange(receipts.Shown(request.Place));
        rows.Add(Group(page, "page", children, new(home ? "views.home" : "views.session"),
            children.Count == 0 ? new(home ? "empty" : "emptyTranscript") : null));
        return rows;
    }
}
