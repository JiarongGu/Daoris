using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Daoris.Hal;

/// <summary>What a watch tells at once: the paths that changed since its reader last took a batch, each once however often
/// it changed (a folder's path for all it holds: one moved in comes as its own path); or that changes were lost, past the
/// caller's bound or the system's own, so the reader looks at everything again (no path then); or that the folder is gone,
/// deleted or moved away, the last batch (never lost as well: there is nothing to look at again).</summary>
public sealed record WatchBatch(IReadOnlySet<FilePath> Paths, bool Lost, bool Gone);

/// <summary>A folder's tree watched (<see cref="IFiles.Watch"/>). Disposing it lets go of what the system holds for it and
/// ends a reader's wait.</summary>
public interface IWatch : IAsyncDisposable
{
    /// <summary>Its batches, each as soon as something is pending after the last was taken, never on a timer: a reader that
    /// takes them as they come sees each change, one that takes them slowly sees them folded. One reader: a second reading,
    /// of this sequence or another, is refused. A skip that throws, a read or a look at the folder the system refuses while
    /// it is still there, or a hold the system will not let go of, ends the reading with its fault: the reader watches
    /// again.</summary>
    IAsyncEnumerable<WatchBatch> Changes();
}

/// <summary>A watch's changes not yet taken, one rule for every implementation, which feeds it what its system tells
/// (<see cref="Changed"/>, <see cref="Lose"/>, <see cref="Leave"/>, <see cref="Fail"/>) on the system's own thread, which it
/// never lets a fault end, and hands it what the system holds for the watch (<see cref="Hold"/>), let go of before its end
/// is told and before a disposal returns. A whole write's temp (<see cref="TempNames.IsTemp"/>) and what the caller skips
/// are passed over before they count against the bound.</summary>
public sealed class Watching : IWatch
{
    readonly object gate = new();
    readonly object releasing = new();   // a release under way, which a disposal waits for
    readonly HashSet<FilePath> pending = [];
    readonly int most;
    readonly Func<FilePath, bool>? skip;
    TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    IDisposable? held;
    Exception? fault;
    bool lost, gone, ended, reading, stopping;

    public Watching(int most, Func<FilePath, bool>? skip)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(most, 1);
        (this.most, this.skip) = (most, skip);
    }

    /// <summary>What the system holds for the watch, let go of at once if the folder is already gone or the watch disposed.</summary>
    public void Hold(IDisposable system)
    {
        lock (gate)
            if (!gone && !ended && fault is null && !stopping)
            {
                held = system;
                return;
            }
        Release(system);
    }

    public void Changed(FilePath path)
    {
        try
        {
            if (TempNames.IsTemp(path.Name) || skip?.Invoke(path) == true) return;
        }
        catch (Exception e)
        {
            Fail(e);   // the caller's skip: its fault goes to its reader, not to the system's thread
            return;
        }
        lock (gate)
        {
            if (gone || ended) return;
            if (!lost && pending.Add(path) && pending.Count > most) LoseAll();
            ready.TrySetResult();
        }
    }

    /// <summary>Changes were lost: what is pending goes, and the reader looks at everything.</summary>
    public void Lose()
    {
        lock (gate)
        {
            if (gone || ended) return;
            LoseAll();
            ready.TrySetResult();
        }
    }

    /// <summary>The folder is gone: the system's hold on it let go of, so it can go, then told in the last batch.</summary>
    public void Leave() => Stop(() => gone = true);

    /// <summary>The watch cannot go on: its reader's next pull throws the fault, and the system's hold is let go of.</summary>
    public void Fail(Exception e) => Stop(() => fault = e);

    /// <summary>The end claimed, then the hold let go of, then the end marked and told: a reader never reads an end the
    /// system still holds, and a hold given meanwhile goes at once. One end at a time, a disposal's included.</summary>
    void Stop(Action mark)
    {
        lock (releasing)
        {
            IDisposable? letGo;
            lock (gate)
            {
                if (gone || ended || fault is not null || stopping) return;
                stopping = true;
                (letGo, held) = (held, null);
            }
            Exception? refused = null;
            try { letGo?.Dispose(); }
            catch (Exception e) { refused = e; }   // what the system would not let go of: the reader's fault, never the caller's
            lock (gate)
            {
                if (ended) return;
                mark();
                fault ??= refused;   // a fault of the watch's own stays the one told
                ready.TrySetResult();
            }
        }
    }

    void Release(IDisposable? system)
    {
        lock (releasing) system?.Dispose();
    }

    void LoseAll()
    {
        pending.Clear();
        lost = true;
    }

    public IAsyncEnumerable<WatchBatch> Changes() => new Reading(this);

    /// <summary>The batches as a sequence whose reading claims the watch's one reader, whichever sequence it is read from.</summary>
    sealed class Reading(Watching watch) : IAsyncEnumerable<WatchBatch>
    {
        public IAsyncEnumerator<WatchBatch> GetAsyncEnumerator(CancellationToken ct = default)
        {
            lock (watch.gate)
            {
                if (watch.reading) throw new InvalidOperationException("a watch has one reader");
                watch.reading = true;
            }
            return watch.Read(ct).GetAsyncEnumerator(ct);
        }
    }

    async IAsyncEnumerable<WatchBatch> Read([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (true)
        {
            WatchBatch? batch = null;
            Exception? failed;
            Task waiting;
            lock (gate)
            {
                if (ended) yield break;
                failed = fault;
                if (failed is null && (pending.Count > 0 || lost || gone))
                {
                    batch = new WatchBatch(pending.ToHashSet(), lost && !gone, gone);
                    pending.Clear();
                    lost = false;
                }
                if (ready.Task.IsCompleted) ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
                waiting = ready.Task;
            }
            if (failed is not null) ExceptionDispatchInfo.Throw(failed);
            if (batch is not null)
            {
                yield return batch;
                if (batch.Gone) yield break;
                continue;
            }
            await waiting.WaitAsync(ct);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (releasing)   // after an end under way: none returns before the hold went
        {
            IDisposable? letGo;
            lock (gate)
            {
                (ended, letGo, held) = (true, held, null);
                ready.TrySetResult();
            }
            letGo?.Dispose();
        }
        return ValueTask.CompletedTask;
    }
}
