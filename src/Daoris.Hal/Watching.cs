using System.Threading.Channels;

namespace Daoris.Hal;

/// <summary>What a watch tells: where to look again, or that it is over.</summary>
public abstract record Change
{
    /// <summary>A file or a folder was made, changed or deleted, or is either end of a rename: look at it again.</summary>
    public sealed record Touched(FilePath Path) : Change;

    /// <summary>Look at everything under the folder again: a folder that appeared there, or changes were lost, then the
    /// watched folder itself.</summary>
    public sealed record Rescan(FilePath Folder) : Change;

    /// <summary>The last change: the folder is gone (<see cref="FileFaultKind.NotFound"/>), or its reads are refused while it
    /// is there. The channel completes after it.</summary>
    public sealed record Ended(FileFault Why) : Change;
}

/// <summary>A folder's tree watched (<see cref="IFiles.Watch"/>). Disposing it lets go of what the system holds for it and
/// completes the channel.</summary>
public interface IWatch : IAsyncDisposable
{
    /// <summary>What changed, each as the system tells it, never on a timer. One reader.</summary>
    ChannelReader<Change> Changes { get; }
}

/// <summary>The watch every implementation shares, over a channel: the implementation tells it what its system tells
/// (<see cref="Touched"/>, <see cref="Appeared"/>, <see cref="Lose"/>, <see cref="End"/>) on the system's own thread, which
/// it never lets a fault end, and hands it what the system holds for the watch (<see cref="Hold"/>), let go of at the end and
/// at a disposal. A whole write's temp (<see cref="TempNames.IsTemp"/>) is passed over. More than <c>most</c> changes
/// waiting untaken are replaced by one <see cref="Change.Rescan"/> of the watched folder, and what changes after it is told
/// again once the reader has taken it.</summary>
public sealed class Watching : IWatch
{
    readonly object gate = new();
    readonly Channel<Change> channel = Channel.CreateUnbounded<Change>();
    readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly FilePath folder;
    readonly int most;
    IDisposable? held;
    bool ended, lost;

    public Watching(FilePath folder, int most)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(most, 1);
        (this.folder, this.most) = (folder, most);
    }

    public ChannelReader<Change> Changes => channel.Reader;

    /// <summary>What the system holds for the watch, let go of at once if the watch is over.</summary>
    public void Hold(IDisposable system)
    {
        lock (gate)
            if (!ended)
            {
                held = system;
                return;
            }
        system.Dispose();
    }

    public void Touched(FilePath path)
    {
        if (!TempNames.IsTemp(path.Name)) Tell(new Change.Touched(path));
    }

    /// <summary>A folder appeared (made, or moved in): everything under it is to be looked at.</summary>
    public void Appeared(FilePath appeared)
    {
        if (!TempNames.IsTemp(appeared.Name)) Tell(new Change.Rescan(appeared));
    }

    /// <summary>Changes were lost: the reader looks at everything again.</summary>
    public void Lose()
    {
        lock (gate)
            if (!ended) Replace();
    }

    /// <summary>The watch cannot go on: the system's hold let go of, then this told last and the channel completed.</summary>
    public void End(FileFault why) => Finish(why);

    /// <summary>Ends the watch; returns once what the system holds is let go of, by this call or by an end under way.</summary>
    public ValueTask DisposeAsync()
    {
        Finish(null);
        return new ValueTask(released.Task);
    }

    void Tell(Change change)
    {
        lock (gate)
        {
            if (ended) return;
            if (lost && channel.Reader.Count > 0) return;   // the rescan waiting says it all
            lost = false;
            if (channel.Reader.Count >= most) Replace();
            else channel.Writer.TryWrite(change);
        }
    }

    void Replace()
    {
        while (channel.Reader.TryRead(out _)) { }
        channel.Writer.TryWrite(new Change.Rescan(folder));
        lost = true;
    }

    /// <summary>Nothing more is told; what the system holds is let go of, and only then the end told and the channel
    /// completed, so a reader that hears of the end finds the folder free.</summary>
    void Finish(FileFault? why)
    {
        IDisposable? letGo;
        lock (gate)
        {
            if (ended) return;
            (ended, letGo, held) = (true, held, null);
        }
        try { letGo?.Dispose(); }
        finally
        {
            if (why is not null) channel.Writer.TryWrite(new Change.Ended(why));
            channel.Writer.TryComplete();
            released.TrySetResult();
        }
    }
}
