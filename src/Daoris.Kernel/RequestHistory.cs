namespace Daoris.Kernel;

/// <summary>One request's predecessor, ending order and latest late acknowledgement.
/// Read again after Changed. Once ended with no take left, the link is final.</summary>
public sealed record RequestLink(long? Re, long? End, long? Late, Task? Changed);

public interface IRequestHistory
{
    Stored? Get(long seq);
    Answer? Ending(long seq);
    RequestLink Link(long seq);
    long AdmittedAt(long seq);
    long DirectStart(long seq);
}

public sealed partial class SqliteStore
{
    readonly Dictionary<long, TaskCompletionSource> waiting = [];

    void Wake(long seq)
    {
        if (waiting.Remove(seq, out var signal)) signal.TrySetResult();
    }

    sealed class HistorySource(SqliteStore store) : IRequestHistory
    {
        public Stored? Get(long seq) => store.Get(seq);
        public Answer? Ending(long seq) => store.Ending(seq);

        // Read and arm under the same lock. A losing taker can still answer
        // late after the request ends. Its release is the final wake.
        public RequestLink Link(long seq)
        {
            lock (store.use)
            {
                var (re, end, late, held) = store.Rows("""
                    SELECT m.re, e.id, (SELECT max(r.seq) FROM messages r JOIN decisions d ON d.seq=r.seq
                        WHERE r.re=m.seq AND d.outcome='late'), EXISTS(SELECT 1 FROM takes t WHERE t.seq=m.seq)
                    FROM messages m LEFT JOIN endings e ON e.seq=m.seq WHERE m.seq=$seq AND m.request=1
                    """, r => (N(r, 0), N(r, 1), N(r, 2), r.GetBoolean(3)), ("$seq", seq)).Single();
                if (end is not null && !held) return new(re, end, late, null);
                if (!store.waiting.TryGetValue(seq, out var signal))
                    store.waiting[seq] = signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return new(re, end, late, signal.Task);
            }
        }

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
    }
}
