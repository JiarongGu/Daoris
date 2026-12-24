using System.Collections.Concurrent;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Repositories;

/// <summary>A branch, by the folder of its repository's main checkout, that may stand elsewhere now and is worth a look; or, with a reason, one that nothing
/// tells of until its next move.</summary>
public readonly record struct LineMove(string Folder, string Branch, string? Lost);

/// <summary>Follows the lines of any number of repositories, each by a watch of its own that lasts for as long as the line is asked for: another set begins and
/// ends only what differs. One change can be told more than once, and none is missed: a watch begins before its line is first read, and one lost is told of
/// as it is lost and again as it is back.</summary>
public sealed class LineWatches : IAsyncDisposable
{
    const int First = 5, Longest = 60;

    readonly HalClient hal;
    readonly RecordWrites writes;
    readonly Dictionary<(string Folder, string Branch), Line> lines = [];
    readonly Channel<(Line By, string? Lost)> moves = Channel.CreateUnbounded<(Line, string?)>();
    readonly List<Task> running = [];
    readonly Lock gate = new();
    // Opening one looks at its folder, and a share that does not answer keeps the platform's place for the look until it does. One such share takes one.
    readonly ConcurrentDictionary<string, SemaphoreSlim> doors = new(StringComparer.OrdinalIgnoreCase);

    internal LineWatches(HalClient hal, RecordWrites writes) => (this.hal, this.writes) = (hal, writes);

    sealed class Line(string folder, string branch) : IDisposable
    {
        readonly Lock gate = new();
        readonly CancellationTokenSource left = new();
        FolderWatch? watch;
        string? standing;
        bool another;

        public string Folder => folder;
        public string Branch => branch;
        public CancellationToken Left => left.Token;
        public TaskCompletionSource Tried { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Dispose() => left.Cancel();

        public void Begin(string? identity)
        {
            lock (gate) (standing, another, watch) = (identity, false, null);
        }

        public void Hold(FolderWatch opened)
        {
            lock (gate) watch = opened;
            if (Another) opened.Dispose();
        }

        /// <summary>Whether a look found another `.git` at the folder than the one this watch began on.</summary>
        public bool Another
        {
            get { lock (gate) return another; }
        }

        public void Met(string identity)
        {
            FolderWatch? old;
            lock (gate)
            {
                if (standing is null || standing == identity) return;
                (another, old) = (true, watch);
            }
            old?.Dispose();
        }
    }

    /// <summary>Follows these and no others. Done once each that is new was tried, so a look after it misses nothing.</summary>
    public Task Follow(IEnumerable<(string Folder, string Branch)> wanted)
    {
        var next = wanted.ToHashSet();
        lock (gate)
        {
            running.RemoveAll(task => task.IsCompletedSuccessfully);
            foreach (var gone in lines.Keys.Where(line => !next.Contains(line)).ToArray())
            {
                lines.Remove(gone, out var line);
                line!.Dispose();
            }
            foreach (var added in next.Where(line => !lines.ContainsKey(line)))
            {
                var line = lines[added] = new(added.Folder, added.Branch);
                running.Add(FollowAsync(line));
            }
            return Task.WhenAll(lines.Values.Select(line => line.Tried.Task));
        }
    }

    public ValueTask<bool> WaitAsync(CancellationToken ct) => moves.Reader.WaitToReadAsync(ct);

    /// <summary>The next move of a line that is still followed.</summary>
    public bool TryTake(out LineMove move)
    {
        while (moves.Reader.TryRead(out var told))
            if (!told.By.Left.IsCancellationRequested)
            {
                move = new(told.By.Folder, told.By.Branch, told.Lost);
                return true;
            }
        move = default;
        return false;
    }

    /// <summary>What a look found at a folder. A `.git` put in the place of the one watched is another folder: the system goes on telling of the old one, so
    /// the new one gets a watch at once.</summary>
    internal void Met(string folder, string? identity)
    {
        if (identity is null) return;
        Line[] there;
        lock (gate) there = [.. lines.Values.Where(line => line.Folder == folder)];
        foreach (var line in there) line.Met(identity);
    }

    async Task FollowAsync(Line line)
    {
        var (ct, git, seconds) = (line.Left, RepositoryCalls.Folder(line.Folder), First);
        void Tell(string? lost = null) => moves.Writer.TryWrite((line, lost));
        await Task.Yield();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string lost;
                DateTimeOffset? opened = null;
                try
                {
                    using var watch = await OpenAsync(line, git, ct);
                    line.Hold(watch);
                    await watch.Ready.WaitAsync(ct);
                    opened = writes.Clock.GetUtcNow();
                    if (!line.Tried.TrySetResult()) Tell();
                    await foreach (var change in watch.WithCancellation(ct))
                        if (MayMove(line.Branch, change)) Tell();
                    if (line.Another) continue;
                    lost = "the subscription ended";
                }
                catch (Exception e) when (!ct.IsCancellationRequested &&
                    (e is HalFault or TimeoutException or OperationCanceledException || writes.Handle.IsTransient(e))) { lost = e.Message; }
                ct.ThrowIfCancellationRequested();
                Tell(lost);
                line.Tried.TrySetResult();
                // A file system can let a watch open and end it at once. Only one that held starts the waits over.
                if (opened is { } since && writes.Clock.GetUtcNow() - since >= TimeSpan.FromSeconds(Longest)) seconds = First;
                await Task.Delay(TimeSpan.FromSeconds(seconds), writes.Clock, ct);
                seconds = Math.Min(seconds * 2, Longest);
            }
        }
        // How a line nobody follows any more was cut off is nobody's to hear.
        catch (Exception e) when (ct.IsCancellationRequested || e is ObjectDisposedException) { }
        finally { line.Tried.TrySetResult(); }
    }

    async Task<FolderWatch> OpenAsync(Line line, string git, CancellationToken ct)
    {
        var door = doors.GetOrAdd(git.StartsWith("//", StringComparison.Ordinal) ? string.Join('/', git.Split('/').Take(4)) : "", _ => new(1));
        await door.WaitAsync(ct);
        try
        {
            // Before the watch begins, so whatever is put there from now on is met as another one.
            line.Begin((await hal.StatAsync(git, writes.Deadline, ct)).Value?.Identity);
            return (await hal.WatchAsync(git, 64, writes.Deadline, ct)).Required();
        }
        finally { door.Release(); }
    }

    /// <summary>Git moves a branch in its own file, in the packed file or, in a reftable repository, in the list of tables, all of them the repository's own
    /// whichever linked checkout the commit was made in. Every commit on any branch also makes folders for its objects, and those move nothing.</summary>
    public static bool MayMove(string branch, FolderChange change) =>
        new[] { "refs/heads/" + branch, "packed-refs", "reftable/tables.list" }.Any(file => change.Path == file ||
            change.Rescan && (change.Path.Length == 0 || file.StartsWith(change.Path + "/", StringComparison.Ordinal)));

    public async ValueTask DisposeAsync()
    {
        Task[] ending;
        lock (gate)
        {
            foreach (var line in lines.Values) line.Dispose();
            lines.Clear();
            ending = [.. running];
        }
        await Task.WhenAll(ending);
    }
}
