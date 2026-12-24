namespace Daoris.Kernel;

public interface IRequestHistory
{
    long AdmittedAt(long seq);
    long DirectStart(long seq);
}

public sealed partial class SqliteStore
{
    sealed class HistorySource(SqliteStore store) : IRequestHistory
    {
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
