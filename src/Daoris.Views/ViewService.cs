using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The views service: it merges the units' row sources into one picture and composes a place from it for the window's module.
/// It judges nothing. A press gets its actor from the seat it came through and goes to the unit that owns the row's kind.
/// Its own state is the owner's seen mark: the moment the window last closed, which "finished since you left" reads.</summary>
public sealed class ViewService : IDisposable
{
    readonly IReadOnlyList<IRowSource> sources;
    readonly FactLog<string> seen;
    readonly IClock clock;
    readonly Action afterPress;
    internal readonly Action<string> log;
    readonly CancellationTokenSource life = new();
    readonly object gate = new();
    readonly Dictionary<string, Row> known = [];
    readonly Dictionary<string, (string Signature, long Version)> made = [];
    TaskCompletionSource pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ViewService(IReadOnlyList<IRowSource> sources, string folder, IClock clock, Action afterPress, Action<string> log)
    {
        this.sources = sources;
        this.clock = clock;
        this.afterPress = afterPress;
        this.log = log;
        Directory.CreateDirectory(folder);
        seen = new FactLog<string>(folder, "seen", clock);
        foreach (var source in sources) _ = Task.Run(() => WatchAsync(source));
    }

    async Task WatchAsync(IRowSource source)
    {
        try
        {
            await foreach (var change in source.Watch(life.Token))
            {
                lock (gate)
                {
                    if (change is Upserted u && (!known.TryGetValue(u.Row.Id, out var last) || last.Version < u.Row.Version)) known[u.Row.Id] = u.Row;
                    else if (change is Removed r && known.TryGetValue(r.Id, out var gone) && gone.Version <= r.Version) known.Remove(r.Id);
                    else continue;
                    var done = pulse;
                    pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    done.SetResult();
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log($"views: {source.Kind} stopped watching: {e.Message}"); }
    }

    /// <summary>Completes when some unit's rows next change.</summary>
    internal Task Changed() { lock (gate) return pulse.Task; }

    /// <summary>The place as rows by id: a root, its sections, the rows chosen for them and what those name as children. A row Views makes
    /// takes a version that rises whenever what it holds changes.</summary>
    internal Dictionary<string, Row> Compose(string place, DateTimeOffset since, int tail)
    {
        lock (gate)
        {
            var layout = Places.Of(place, known.Values, since, tail);
            var rows = new Dictionary<string, Row>();
            void Take(string id)
            {
                if (rows.ContainsKey(id) || !known.TryGetValue(id, out var row)) return;
                rows[id] = row;
                foreach (var child in row.Children) Take(child);
            }
            Row Make(string id, string title, IReadOnlyList<string> children, string kind, Text? detail = null)
            {
                var signature = string.Join('|', children) + "#" + System.Text.Json.JsonSerializer.Serialize(detail);
                var version = made.TryGetValue(id, out var last) ? last.Signature == signature ? last.Version : last.Version + 1 : 1;
                made[id] = (signature, version);
                return new Row(id, kind, version, Text.Of(title), detail, RowState.Idle, null, null, null, [], new Evidence("measured", clock.Now, null), children);
            }
            foreach (var section in layout.Sections)
            {
                foreach (var member in section.Members) Take(member);
                rows[section.Id] = Make(section.Id, section.Title, section.Members, "section", section.Detail);
            }
            rows[layout.Root] = Make(layout.Root, layout.Title, [.. layout.Sections.Select(s => s.Id)], "place");
            return rows;
        }
    }

    /// <summary>A press: the owner's only; the row's own unit judges it and answers.</summary>
    public async Task<Answer> PressAsync(Actor by, Press press, CancellationToken ct)
    {
        if (by.Kind != ActorKind.Owner) return new Answer(null, new Words("views.refused.channel"));
        Row? row;
        lock (gate) known.TryGetValue(press.RowId, out row);
        if (row is null) return new Answer(null, new Words("views.refused.row"));
        var source = sources.FirstOrDefault(s => s.Kind == row.Kind);
        if (source is null) return new Answer(null, new Words("views.refused.acts"));
        var answer = await source.PressAsync(press, ct);
        afterPress();
        return answer;
    }

    /// <summary>The moment the owner's window last closed (the minimum when it never has): what "finished since you left" reads.</summary>
    public DateTimeOffset Since => seen.Read().Select(e => e.At).DefaultIfEmpty(DateTimeOffset.MinValue).Max();

    /// <summary>The window closed: the seen mark moves to now.</summary>
    public void MarkLeft() => seen.Append("left");

    public void Dispose() => life.Cancel();
}
