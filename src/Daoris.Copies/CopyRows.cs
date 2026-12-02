using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>The copies as rows (kind "copy"): one per slot and one per take waiting. State, wait and since are judged here from the
/// keepers' facts; no path is shown (a copy's folder is the owner's to open, by the act the desktop answers), and a press names a verb the row offered or is refused.</summary>
internal sealed class CopyRows : IRowSource
{
    public const string RowKind = "copy", OpenFolder = "open-folder";

    readonly Func<Task<IReadOnlyList<Keeper>>> started;
    readonly Func<IReadOnlyList<Keeper>> keepers;
    readonly IClock clock;
    readonly Action<string>? open;
    readonly object building = new();   // one refresh at a time, so an older reading never replaces a newer one
    int ticking, poked;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];   // the highest version each row id has had, kept after its removal
    readonly long start;
    /// <summary>How often a watched held copy is read again: its work changes in its folder with no word to the keeper.</summary>
    static readonly TimeSpan Poll = TimeSpan.FromSeconds(4);

    public CopyRows(Func<Task<IReadOnlyList<Keeper>>> started, Func<IReadOnlyList<Keeper>> keepers, IClock clock, Action<string>? open = null)
    {
        this.open = open;
        this.started = started;
        this.keepers = keepers;
        this.clock = clock;
        start = clock.Now.ToUnixTimeMilliseconds();
    }

    public string Kind => RowKind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await started();
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        Refresh();
        lock (gate)
        {
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        Tick();
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally
        {
            lock (gate) watchers.Remove(channel);
        }
    }

    /// <summary>One timer for the source, whoever watches: it runs while any watcher is there and ends with the last.</summary>
    void Tick()
    {
        if (Interlocked.Exchange(ref ticking, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(Poll);
            try { while (await timer.WaitForNextTickAsync()) { lock (gate) if (watchers.Count == 0) break; Refresh(); } }
            finally { Interlocked.Exchange(ref ticking, 0); }
        });
    }

    /// <summary>Asks for a refresh off the caller's thread (a keeper's act ends and must not wait for the copy's files to be read); asks that arrive meanwhile are one.</summary>
    public void Poke()
    {
        if (Interlocked.Exchange(ref poked, 1) == 1) return;
        _ = Task.Run(() => { Interlocked.Exchange(ref poked, 0); Refresh(); });
    }

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        await started();
        Row? row;
        Refresh();
        lock (gate)
        {
            row = known.GetValueOrDefault(press.RowId).Row;
        }
        if (row is null) return Refuse(CopyWords.RefusedRow, ("id", press.RowId));
        if (row.Acts.All(a => a.Verb != press.Verb)) return Refuse(CopyWords.RefusedVerb, ("verb", press.Verb));

        var keeper = keepers().Single(k => press.RowId.StartsWith(k.Name + "/", StringComparison.Ordinal));
        var number = press.RowId[(keeper.Name.Length + 3)..];
        if (press.Verb == OpenFolder)
        {
            open!(keeper.FolderOf(int.Parse(number[..number.IndexOf('/')], CultureInfo.InvariantCulture)));
            return new Answer(row, null);
        }
        try { await keeper.RemoveAsync(int.Parse(number, CultureInfo.InvariantCulture), ct); }
        catch (CopyRefusedException e) { return new Answer(null, e.Reason); }
        Refresh();
        lock (gate) return new Answer(row with { Version = high[row.Id], State = RowState.Off, Acts = [] }, null);
    }

    /// <summary>Reads the keepers again and sends each row that differs from the one last sent, with a higher version.</summary>
    public void Refresh()
    {
        lock (building)
        {
            var current = keepers().SelectMany(Build).ToList();   // read outside the gate: git is slow, and a watcher or a press must not wait for it
            lock (gate) Apply(current);
        }
    }

    void Apply(List<Row> current)
    {
        foreach (var fresh in current)
        {
            var content = JsonSerializer.Serialize(fresh);
            if (known.TryGetValue(fresh.Id, out var last) && last.Content == content) continue;
            var version = high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : start;   // a first sight starts at the clock
            high[fresh.Id] = version;
            var row = fresh with { Version = version };
            known[row.Id] = (content, row);
            Send(new Upserted(row));
        }
        foreach (var gone in known.Keys.Except(current.Select(r => r.Id)).ToList())
        {
            known.Remove(gone);
            Send(new Removed(gone, ++high[gone]));
        }
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }

    static Answer Refuse(string key, params (string, string)[] args) => new(null, CopyWords.Say(key, args));

    IEnumerable<Row> Build(Keeper keeper)
    {
        var (slots, waits) = keeper.View();
        foreach (var s in slots)
        {
            var id = $"{keeper.Name}/k-{s.N}";
            var title = Text.Written($"{keeper.Name} k-{s.N}");
            var evidence = new Evidence("read", s.Since, null);
            if (s.Refused is not null)   // a removal that could not finish is offered again; a stranger is left as found
                yield return new Row(id, RowKind, 0, title, new Text(s.Refused, null), RowState.NeedsYou, s.Refused.Key is CopyWords.Stranger or CopyWords.Unusable ? null : Text.Of(CopyWords.WaitsYou), s.Since, null,
                    s.Refused.Key == CopyWords.Unusable ? [new Act("remove", CopyWords.Say(CopyWords.ActRemove), true)] : [], evidence, []);
            else if (s.Held)
            {
                // A held copy is about its branch (the key a line is published under) and states where it is and what it holds against its base, for the session rail.
                yield return new Row(id, RowKind, 0, title, Text.Written(s.Branch ?? ""), RowState.Working, null, s.Since, null, [], evidence, [], Subject: s.Branch);
                yield return new Row($"{id}/folder", "fact", 0, Text.Of(CopyWords.FactFolder), Text.Of(CopyWords.FactFolderHeld), RowState.Idle, null, s.Since, null,   // the copy's id is no row's text
                    open is null ? [] : [new Act(OpenFolder, CopyWords.Say(CopyWords.ActOpenFolder), false)], evidence, [], Shape.Fact, s.Branch, Class: "folder");
                var seen = keeper.ChangesOf(s);
                foreach (var (sha, message, at) in seen.Commits)
                    yield return new Row($"{id}/commit/{sha}", "change", 0, Text.Written(message), Text.Written(sha), RowState.Idle, null, at, null, [], new Evidence("read", at, null), [], Shape.Fact, s.Branch, Class: "commit");
                foreach (var (path, added, removed, binary) in seen.Files)
                    yield return new Row($"{id}/file/{Uri.EscapeDataString(path)}", "change", 0, Text.Written(path),
                        binary ? Text.Of(CopyWords.FileBinary) : Text.Of(CopyWords.File, new Dictionary<string, string> { ["added"] = added.ToString(CultureInfo.InvariantCulture), ["removed"] = removed.ToString(CultureInfo.InvariantCulture) }),
                        RowState.Idle, null, null, null, [], evidence, [], Shape.Fact, s.Branch, Class: "file", Figures: new Dictionary<string, long> { ["added"] = added, ["removed"] = removed });
            }
            else
                yield return new Row(id, RowKind, 0, title, Text.Of(CopyWords.SlotIdle), RowState.Idle, null, s.Since, null,
                    [new Act("remove", CopyWords.Say(CopyWords.ActRemove), true)], evidence, []);
        }
        foreach (var w in waits)
            yield return new Row($"{keeper.Name}/wait-{w.Id}", RowKind, 0, Text.Written($"{keeper.Name} {w.Branch}"),
                Text.Of(CopyWords.WaitPlace, new Dictionary<string, string> { ["place"] = w.Place.ToString(CultureInfo.InvariantCulture) }),
                RowState.Waiting, new Text(w.Reason, null), w.Since, null, [], new Evidence("read", w.Since, null), []);
    }
}
