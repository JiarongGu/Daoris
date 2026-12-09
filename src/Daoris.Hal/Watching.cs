using System.Runtime.CompilerServices;

namespace Daoris.Hal;

/// <summary>What a watch tells at once: the paths that changed since its reader last took a batch, each once however often
/// it changed (a folder's path for all it holds: one moved in comes as its own path); or that changes were lost, past the
/// caller's bound or the system's own, so the reader looks at everything again (no path then); or that the folder is gone,
/// deleted or moved away, the last batch.</summary>
public sealed record WatchBatch(IReadOnlySet<FilePath> Paths, bool Lost, bool Gone);

/// <summary>A folder's tree watched (<see cref="IFiles.Watch"/>). Disposing it lets go of what the system holds for it and
/// ends a reader's wait.</summary>
public interface IWatch : IAsyncDisposable
{
    /// <summary>Its batches, each as soon as something is pending after the last was taken, never on a timer: a reader that
    /// takes them as they come sees each change, one that takes them slowly sees them folded. One reader: a second is refused.</summary>
    IAsyncEnumerable<WatchBatch> Changes();
}

/// <summary>A watch's changes not yet taken, one rule for every implementation, which feeds it what its system tells
/// (<see cref="Changed"/>, <see cref="Lose"/>, <see cref="Leave"/>) and hands it what the system holds for the watch to
/// let go of (<see cref="Hold"/>), at the folder's end or the watch's disposal. A whole write's temp
/// (<see cref="TempNames.IsTemp"/>) and what the caller skips are passed over before they count against the bound.</summary>
public sealed class Watching : IWatch
{
    readonly object gate = new();
    readonly HashSet<FilePath> pending = [];
    readonly int most;
    readonly Func<FilePath, bool>? skip;
    TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    IDisposable? held;
    bool lost, gone, ended, reading;

    public Watching(int most, Func<FilePath, bool>? skip)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(most, 1);
        (this.most, this.skip) = (most, skip);
    }

    /// <summary>What the system holds for the watch, let go of at once if the folder is already gone or the watch disposed.</summary>
    public void Hold(IDisposable system)
    {
        lock (gate)
            if (!gone && !ended)
            {
                held = system;
                return;
            }
        system.Dispose();
    }

    public void Changed(FilePath path)
    {
        if (TempNames.IsTemp(path.Name) || skip?.Invoke(path) == true) return;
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

    /// <summary>The folder is gone: told in the last batch, and the system's hold on it let go of now, so it can go.</summary>
    public void Leave()
    {
        IDisposable? letGo;
        lock (gate)
        {
            if (gone || ended) return;
            (gone, letGo, held) = (true, held, null);
            ready.TrySetResult();
        }
        letGo?.Dispose();
    }

    void LoseAll()
    {
        pending.Clear();
        lost = true;
    }

    public IAsyncEnumerable<WatchBatch> Changes()
    {
        lock (gate)
        {
            if (reading) throw new InvalidOperationException("a watch has one reader");
            reading = true;
        }
        return Read();
    }

    async IAsyncEnumerable<WatchBatch> Read([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (true)
        {
            WatchBatch? batch = null;
            Task waiting;
            lock (gate)
            {
                if (ended) yield break;
                if (pending.Count > 0 || lost || gone)
                {
                    batch = new WatchBatch(pending.ToHashSet(), lost, gone);
                    pending.Clear();
                    lost = false;
                }
                if (ready.Task.IsCompleted) ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
                waiting = ready.Task;
            }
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
        IDisposable? letGo;
        lock (gate)
        {
            (ended, letGo, held) = (true, held, null);
            ready.TrySetResult();
        }
        letGo?.Dispose();
        return ValueTask.CompletedTask;
    }
}
