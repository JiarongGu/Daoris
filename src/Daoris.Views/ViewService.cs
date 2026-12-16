using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>A from-start watch. Row receives the same watch in replay and live order. CaughtUp marks the last
/// position covered by replay, even when no row of these kinds was at that position.</summary>
public sealed record RecordWatch(IEnumerable<string> Kinds, Action<Read> Row, Action<long> CaughtUp);

/// <summary>Single-use for one window watch. After a reader fault or stop, replay into a
/// fresh service. A snapshot sees a whole step, including both sessions when a helper starts.</summary>
public sealed class ViewService
{
    readonly Lock gate = new();
    readonly TaskCompletionSource<long> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Dictionary<string, SessionRows> histories = [];
    readonly PermissionReceipts receipts = new();
    SessionTable table = new();
    OpenRequest? shown;
    Dictionary<string, Row> sent = [];
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long position, painted, seq;
    DateTimeOffset at;

    public ViewService() => Watch = new([.. SessionFact.Watched, .. PermissionReceipts.Watched], Apply, CaughtUp);

    public RecordWatch Watch { get; }
    public Task<long> Ready => ready.Task;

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
            if (PermissionReceipts.Watched.Contains(read.Message.Message.Kind))
            {
                if (receipts.Fold(read) && shown is not null) changed.TrySetResult();
                return;
            }
            var fact = SessionFact.Read(read.Message.Message);
            var after = table.Fold(fact, read.Message.Seq);
            void Update(string id)
            {
                if (!histories.TryGetValue(id, out var history))
                    histories[id] = history = new((SessionFact.Requested)fact, read.Message.At);
                history.Apply(table.Sessions.GetValueOrDefault(id), after.Sessions[id], fact, read);
            }
            if (fact is SessionFact.Requested { Parent: { } parent }) Update(parent.Session);
            Update(fact.Session);
            table = after;
            if (shown is not null) changed.TrySetResult();
        }
    }

    public SnapshotMsg Open(OpenRequest request)
    {
        lock (gate)
        {
            if (!Ready.IsCompletedSuccessfully) throw new InvalidOperationException("Window replay is still in progress.");
            var rows = Compose(request);
            sent = rows.ToDictionary(r => r.Id);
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
            List<Row> upsert = [];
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
            if (prior is not null && prior.Children.SequenceEqual(children) &&
                prior.Words.Args?.GetValueOrDefault("number") == title?.Args?.GetValueOrDefault("number")) return prior;
            return new(id, kind, position, title ?? new($"views.{kind}"), prior?.Since ?? at, at, new(0)) { Children = children, Detail = detail };
        }

        var page = $"place/{request.Place}";
        var sessions = histories.Values.Select(h => h.Header).OrderByDescending(s => s.Version).ToList();
        List<Row> rows = [Group("place/shell", "shell", ["sessions", page]), Group("sessions", "list", [.. sessions.Select(s => s.Id)]), .. sessions];
        var children = new List<string>();
        if (request.Place == "home")
        {
            if (sessions.Count > 0) children.Add(sessions[0].Id);
        }
        else
        {
            const string prefix = "session/";
            if (!request.Place.StartsWith(prefix, StringComparison.Ordinal) || !histories.TryGetValue(request.Place[prefix.Length..], out var history))
                throw new ArgumentException("Unknown place.", nameof(request));
            var tail = Math.Max(1, request.Tail ?? 50);
            if (history.Count > tail)
            {
                var earlier = Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", history.Count - tail));
                rows.Add(earlier);
                children.Add(earlier.Id);
            }
            foreach (var row in history.Tail(tail, table.Sessions[request.Place[prefix.Length..]]))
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
