namespace Daoris.Kernel;

/// <summary>A charter member's broadcasts following kernel asks. The reader
/// can reject an opaque body before it occupies a place in the tail.</summary>
public sealed record RequestSelection(Attrs Publisher, string Kind, string Answer, string GroupPath, int Tail,
    Func<IRequestHistory, RequestLink, bool>? Accept = null);

public sealed record RequestLink(long Seq, long Ask, long? End, bool Answered, long? Resolution, long? Late);

public interface IRequestHistory
{
    Stored? Get(long seq);
    Answer? Ending(long seq);
    long AdmittedAt(long seq);
    long DirectStart(long seq);
    bool Matches(RequestSelection selection, long seq);
    IRequestReader Follow(RequestSelection selection);
}

public interface IRequestReader
{
    (IReadOnlyList<RequestLink> Links, Task Changed) Read();
}

public sealed partial class SqliteStore
{
    // Identical selections share the same immutable snapshot and wake. A
    // reader never edits another selection's outstanding or visible links.
    readonly Dictionary<RequestSelection, HistoryReader> histories = [];

    sealed class HistorySource(SqliteStore store) : IRequestHistory
    {
        public Stored? Get(long seq) => store.Get(seq);
        public Answer? Ending(long seq) => store.Ending(seq);

        // Both positions are in decision order. A give-back and another
        // take record a new start. Reclaiming a held receipt preserves it.
        public long AdmittedAt(long seq)
        {
            lock (store.use)
                return store.Rows("SELECT id FROM decisions WHERE seq=$seq AND pos IS NOT NULL",
                    r => r.GetInt64(0), ("$seq", seq)).Single();
        }

        public long DirectStart(long seq)
        {
            lock (store.use)
                return store.Rows("SELECT id FROM decisions WHERE seq=$seq AND outcome='started' ORDER BY id DESC LIMIT 1",
                    r => r.GetInt64(0), ("$seq", seq)).Single();
        }

        public bool Matches(RequestSelection selection, long seq)
        {
            lock (store.use)
                return store.Linked(selection, seq).Any(row => selection.Accept?.Invoke(this, row.Link) != false);
        }

        public IRequestReader Follow(RequestSelection selection)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(selection.Tail);
            lock (store.use)
            {
                if (store.histories.TryGetValue(selection, out var index)) return index;
                index = new HistoryReader(store, selection);
                store.histories.Add(selection, index);
                return index;
            }
        }
    }

    // Scan this publisher's kind once to open the index. Thereafter every
    // lookup, including a live take, starts at one message's primary key.
    List<(RequestLink Link, string Bucket)> Linked(RequestSelection selection, long? seq)
    {
        var where = seq is null ? "ORDER BY resolved DESC, m.seq DESC" : "AND m.seq=$seq";
        return Rows($"""
            SELECT m.seq, g.seq, e.id, e.reply IS NOT NULL,
              CASE WHEN e.reply IS NULL THEN e.id ELSE a.id END AS resolved,
              coalesce(CASE WHEN json_valid(m.body) THEN json_extract(m.body, $path) END, m.subject)
            FROM messages m
            JOIN consumers c ON c.id=m.sender AND c.parent IS NULL AND c.attrs=$publisher
            JOIN messages g ON g.seq=m.re AND g.kind=$ask AND g.sender IS NULL AND g.request=1 AND g.re IS NOT NULL
            LEFT JOIN endings e ON e.seq=m.seq
            LEFT JOIN endings a ON a.seq=g.seq
            WHERE m.kind=$kind AND m.request=1 AND m.about IS NULL AND json_valid(m.body)
              AND EXISTS (SELECT 1 FROM decisions d WHERE d.seq=m.seq AND d.outcome='allowed')
              {where}
            """, r => (new RequestLink(r.GetInt64(0), r.GetInt64(1), N(r, 2), r.GetBoolean(3), N(r, 4), null), r.GetString(5)),
            ("$publisher", selection.Publisher.ToJson()), ("$kind", selection.Kind), ("$ask", Kinds.Ask),
            ("$path", selection.GroupPath), ("$seq", seq));
    }

    sealed class HistoryReader : IRequestReader
    {
        readonly SqliteStore store;
        readonly RequestSelection selection;
        readonly Dictionary<long, RequestLink> visible = [];
        readonly Dictionary<string, SortedSet<(long Order, long Seq)>> tails = [];
        ILookup<long, long> waiting = null!, lateReplies = null!;
        readonly HashSet<long> refresh = [];
        TaskCompletionSource signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IReadOnlyList<RequestLink> snapshot = [];

        public HistoryReader(SqliteStore store, RequestSelection selection)
        {
            this.store = store;
            this.selection = selection;
            foreach (var (link, bucket) in store.Linked(selection, null)) Include(link, bucket);
            Publish();
        }

        void Include(RequestLink link, string bucket)
        {
            if (link.Resolution is long order && tails.TryGetValue(bucket, out var full) && full.Count >= selection.Tail &&
                (order, link.Seq).CompareTo(full.Min) < 0)
            {
                // Several resolutions may have arrived since the last read.
                // A previously pending link can already be outside its tail.
                visible.Remove(link.Seq);
                return;
            }
            if (!visible.ContainsKey(link.Seq) && selection.Accept?.Invoke(store.History, link) == false) return;
            if (!tails.TryGetValue(bucket, out var tail)) tails.Add(bucket, tail = []);
            if (link.Resolution is long end && tail.Add((end, link.Seq)) && tail.Count > selection.Tail)
            {
                visible.Remove(tail.Min.Seq);
                tail.Remove(tail.Min);
            }
            var late = store.Rows("""
                SELECT max(r.seq) FROM messages r JOIN decisions d ON d.seq=r.seq
                WHERE r.re IN ($seq, $ask) AND r.kind=$answer AND d.outcome='late'
                """, r => N(r, 0), ("$seq", link.Seq), ("$ask", link.Answered ? link.Ask : null),
                ("$answer", selection.Answer)).Single();
            visible[link.Seq] = link with { Late = late };
        }

        // Under the commit lock, only mark affected ids. Never run a reader's
        // body decoder on the writer. An admission can end before the first take.
        public void Committed(Changes batch)
        {
            foreach (var m in batch.Messages)
            {
                if (m.Message is { Request: true, About: null, Re: not null } && m.Message.Kind == selection.Kind &&
                    batch.Decisions.Any(d => d.Seq == m.Seq && d.Outcome == "allowed")) refresh.Add(m.Seq);
                if (m.Message.Kind == selection.Answer && m.Message.Re is long target &&
                    batch.Decisions.Any(d => d.Seq == m.Seq && d.Outcome == "late"))
                    refresh.UnionWith(lateReplies[target]);
            }
            foreach (var seq in batch.Closed.Keys) refresh.UnionWith(waiting[seq]);
            if (refresh.Count > 0) signal.TrySetResult();
        }

        void Publish()
        {
            snapshot = visible.Values.OrderByDescending(l => l.Resolution ?? l.End).ThenByDescending(l => l.Seq).ToArray();
            waiting = snapshot.Where(l => l.Resolution is null).ToLookup(l => l.Answered ? l.Ask : l.Seq, l => l.Seq);
            lateReplies = snapshot.SelectMany(l => l.Answered ? new[] { l.Seq, l.Ask } : [l.Seq],
                (l, target) => (target, l.Seq)).ToLookup(p => p.target, p => p.Seq);
        }

        public (IReadOnlyList<RequestLink> Links, Task Changed) Read()
        {
            lock (store.use)
            {
                if (refresh.Count != 0)
                {
                    foreach (var seq in refresh)
                        foreach (var (link, bucket) in store.Linked(selection, seq)) Include(link, bucket);
                    refresh.Clear();
                    Publish();
                    signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                return (snapshot, signal.Task);
            }
        }
    }
}
