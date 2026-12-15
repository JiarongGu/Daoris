namespace Daoris.Kernel;

/// <summary>A charter member's requests following kernel asks. Only the record reader
/// projects a grouping field from the body. Routing never depends on it.</summary>
public sealed record RequestSelection(Attrs Publisher, string Kind, string Answer, string GroupPath, int Tail);

/// <summary>Ending ids order resolutions even when the request ended without a reply.
/// An unanswered request ends independently of any other request on the same ask.</summary>
public sealed record RequestLink(long Seq, long Ask, long? End, bool Answered, long? Resolution, long? Late);

public interface IRequestHistory
{
    Stored? Get(long seq);
    Answer? Ending(long seq);
    // A reader can reject an opaque body. Omit its id before ranking and
    // before registering interest in any endings.
    (IReadOnlyList<RequestLink> Links, Task Changed) Read(RequestSelection selection, IReadOnlySet<long>? omit = null);
}

public sealed partial class SqliteStore
{
    // The window is the sole reader. Replace its interest set atomically with
    // the read, so a commit during subsequent detail lookups cannot be missed.
    sealed class HistoryReader(SqliteStore store) : IRequestHistory
    {
        readonly HashSet<long> open = [];
        readonly HashSet<long> visible = [];
        TaskCompletionSource? signal;
        string? answer;

        public Stored? Get(long seq) => store.Get(seq);
        public Answer? Ending(long seq) => store.Ending(seq);

        public void Committed(Changes batch)
        {
            if (signal is null) return;
            if (!open.Overlaps(batch.Closed.Keys) && !batch.Decisions.Any(d => d.Outcome == "late" &&
                batch.Messages.Any(m => m.Seq == d.Seq && m.Message.Kind == answer &&
                    m.Message.Re is long seq && visible.Contains(seq)))) return;
            signal.TrySetResult();
            signal = null;
        }

        public (IReadOnlyList<RequestLink> Links, Task Changed) Read(RequestSelection selection, IReadOnlySet<long>? omit)
        {
            lock (store.use)
            {
                // Rank ids first. Only the tail and outstanding requests need
                // messages, answers, held inputs or a search for late replies.
                var links = store.Rows("""
                    WITH linked AS (
                      SELECT m.seq, g.seq AS ask, e.id AS ending, e.reply,
                        CASE WHEN e.reply IS NULL THEN e.id ELSE a.id END AS resolved,
                        coalesce(CASE WHEN json_valid(m.body) THEN json_extract(m.body, $path) END, m.subject) AS bucket
                      FROM messages m
                      JOIN consumers c ON c.id=m.sender AND c.parent IS NULL AND c.attrs=$publisher
                      JOIN messages g ON g.seq=m.re AND g.kind=$ask AND g.sender IS NULL AND g.request=1 AND g.re IS NOT NULL
                      LEFT JOIN endings e ON e.seq=m.seq
                      LEFT JOIN endings a ON a.seq=g.seq
                      WHERE m.kind=$kind AND m.request=1 AND m.about IS NULL AND json_valid(m.body)
                        AND m.seq NOT IN (SELECT value FROM json_each($omit))
                        AND EXISTS (SELECT 1 FROM decisions d WHERE d.seq=m.seq AND d.outcome='allowed')
                    ), ranked AS (
                      SELECT *, row_number() OVER (PARTITION BY bucket ORDER BY resolved DESC, seq DESC) AS rank
                      FROM linked
                    )
                    SELECT seq, ask, ending, reply IS NOT NULL, resolved,
                      (SELECT max(r.seq) FROM messages r JOIN decisions d ON d.seq=r.seq
                       WHERE r.re IN (ranked.seq, CASE WHEN ranked.reply IS NOT NULL THEN ranked.ask END)
                         AND r.kind=$answer AND d.outcome='late') AS late
                    FROM ranked WHERE resolved IS NULL OR rank <= $tail
                    ORDER BY coalesce(resolved, ending) DESC, seq DESC
                    """, r => new RequestLink(r.GetInt64(0), r.GetInt64(1), N(r, 2), r.GetBoolean(3), N(r, 4), N(r, 5)),
                    ("$publisher", selection.Publisher.ToJson()), ("$kind", selection.Kind), ("$ask", Kinds.Ask),
                    ("$omit", omit is null ? "[]" : System.Text.Json.JsonSerializer.Serialize(omit)),
                    ("$path", selection.GroupPath), ("$answer", selection.Answer), ("$tail", selection.Tail));
                open.Clear();
                visible.Clear();
                foreach (var link in links)
                {
                    if (link.End is null) open.Add(link.Seq);
                    else if (link.Resolution is null) open.Add(link.Ask);
                    visible.Add(link.Seq);
                    if (link.Answered) visible.Add(link.Ask);
                }
                answer = selection.Answer;
                signal ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
                return (links, signal.Task);
            }
        }
    }
}
