using System.Threading.Channels;

namespace Daoris.Hal;

public abstract record Change
{
    public sealed record Touched(FilePath Path) : Change;

    public sealed record Rescan(FilePath Folder) : Change;

    /// <summary>The last change; the channel completes after it.</summary>
    public sealed record Ended(FileFault Why) : Change;
}

public interface IWatch : IAsyncDisposable
{
    /// <summary>One reader.</summary>
    ChannelReader<Change> Changes { get; }

    /// <summary>Done once every change from then on is told. A system that takes its time to watch gives the watch at once and this later, so nobody is held up
    /// by it; one that cannot watch ends the changes, and this fails with the same <see cref="FileFault"/>.</summary>
    Task Ready => Task.CompletedTask;
}

/// <summary>The implementation tells it what its system tells, on the system's own thread, which no fault may end.</summary>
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

    public void Appeared(FilePath appeared)
    {
        if (!TempNames.IsTemp(appeared.Name)) Tell(new Change.Rescan(appeared));
    }

    public void Lose()
    {
        lock (gate)
            if (!ended) Replace();
    }

    public void End(FileFault why) => Finish(why);

    /// <summary>Returns once what the system holds is let go of, by this call or by an end under way.</summary>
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

    /// <summary>The hold is let go of before the end is told, so a reader that hears of it finds the folder free.</summary>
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
