using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>One window, one watch. A snapshot can only see a whole step of the reader, including
/// the changes to both sessions when a helper starts.</summary>
public sealed class ViewService
{
    readonly Lock gate = new();
    readonly TaskCompletionSource<long> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Dictionary<string, SessionRows> histories = [];
    readonly IStore store;
    SessionTable table = new();
    long position, seq;
    DateTimeOffset at;

    public ViewService(IStore store)
    {
        this.store = store;
        Watch = new(SessionFact.Watched, Apply, CaughtUp);
    }

    public WindowWatch Watch { get; }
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
            var fact = SessionFact.Read(read.Message.Message);
            var after = table.Fold(fact, read.Message.Seq);
            void Update(string id)
            {
                if (!histories.TryGetValue(id, out var history)) histories[id] = history = new();
                history.Apply(table.Sessions.GetValueOrDefault(id), after.Sessions[id], fact, read, store);
            }
            if (fact is SessionFact.Requested { Parent: { } parent }) Update(parent.Session);
            Update(fact.Session);
            table = after;
            position = read.Pos;
            at = read.Message.At;
        }
    }

    /// <summary>The same session.window detail a context request would return, built only on expansion.</summary>
    public string Context(string id)
    {
        Session session;
        lock (gate) session = table.Sessions[id];
        return SessionContext.Of(session);
    }

    public SnapshotMsg Open(OpenRequest request)
    {
        lock (gate)
        {
            if (!Ready.IsCompletedSuccessfully) throw new InvalidOperationException("Window replay is still in progress.");
            var rows = Compose(request);
            return new(request.Place, ++seq, rows);
        }
    }

    List<Row> Compose(OpenRequest request)
    {
        Row Group(string id, string kind, IReadOnlyList<string> children) =>
            new(id, kind, position, new($"views.{kind}"), at, at, new(0)) { Children = children };

        var page = $"place/{request.Place}";
        var sessions = histories.Values.Select(h => h.Header).OrderByDescending(s => s.Version).ToList();
        List<Row> rows = [Group("place/shell", "shell", ["sessions", page]), Group("sessions", "list", [.. sessions.Select(s => s.Id)]), .. sessions];
        var children = new List<string>();
        if (request.Place != "home")
        {
            const string prefix = "session/";
            if (!request.Place.StartsWith(prefix, StringComparison.Ordinal) || !histories.TryGetValue(request.Place[prefix.Length..], out var history))
                throw new ArgumentException("Unknown place.", nameof(request));
            var tail = Math.Max(1, request.Tail ?? 50);
            if (history.Count > tail)
            {
                var earlier = Group($"{page}/earlier", "earlier", []) with { Words = Words.Number("views.earlier", history.Count - tail) };
                rows.Add(earlier);
                children.Add(earlier.Id);
            }
            foreach (var row in history.Tail(tail, table.Sessions[request.Place[prefix.Length..]]))
            {
                children.Add(row.Id);
                rows.Add(row);
            }
        }
        rows.Add(Group(page, "page", children) with { Words = new(request.Place == "home" ? "views.home" : "views.session") });
        return rows;
    }
}
