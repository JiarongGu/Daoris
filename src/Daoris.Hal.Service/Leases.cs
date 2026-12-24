using System.Runtime.CompilerServices;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>A service's own leases and watches (`38-hal-service.md`, section 8): each open judged and recorded once, what it opens handed beside the reply
/// and held in the table under its opener; a lease's uses are its holder's own calls into the platform and a watch's changes the platform's channel, never
/// asked or recorded.</summary>
sealed class Leases(IFiles files, IRepositories? repositories, Table table)
{
    public async Task<Reply> Act(Read taken, long asker)
    {
        var (m, seq) = (taken.Message.Message, taken.Message.Seq);
        try
        {
            var (path, name, lease) = (PathOf(m, HalProtocol.AttrNames.Path), Table.Generated(seq), m.Kind != HalProtocol.OpenWatch);
            var named = lease ? HalProtocol.AttrNames.Lease : HalProtocol.AttrNames.Watch;
            var ended = new Message(lease ? HalProtocol.LeaseEnded : HalProtocol.WatchEnded, name)
            {
                About = asker, Re = seq, Attrs = Attrs.None.With(named, name).With(HalProtocol.AttrNames.Path, path.Text).With(HalProtocol.AttrNames.For, asker),
            };
            var kept = m.Kind switch
            {
                HalProtocol.OpenWatch => Watch(m, path, ended),
                HalProtocol.OpenRepository => await Read(m, path, ended).ConfigureAwait(false),
                _ => await Lease(m, path, ended).ConfigureAwait(false),
            };
            table.Hold(name, asker, kept);
            return new(null, "", kept.Hand(), kept.Answered);
        }
        catch (Unread e) { return new(null, HalProtocol.ToBody(new { why = e.Message.ReplaceLineEndings(" ") })); }
        catch (FileFault f) { return Reply.Failed(f.Kind, f.Message); }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    /// <summary>The folder need not be there: a first run makes it through the lease.</summary>
    async Task<Kept> Lease(Message m, FilePath folder, Message ended)
    {
        var write = Writes(m);
        if (await files.StatAsync(folder).ConfigureAwait(false) is { Kind: EntryKind.File }) throw new FileFault(FileFaultKind.Taken, folder, $"'{folder}' is a file");
        return new Leased(files, folder, write, table, ended);
    }

    static bool Writes(Message m) =>
        Text(m, HalProtocol.AttrNames.Write) switch { null => false, "true" => true, _ => throw new ArgumentException("write is the text `true`, or absent") };

    /// <summary>A repository that cannot be read here is no fault of the act: it is answered done, with the reason and no lease.</summary>
    sealed class Unread(string why) : Exception(why);

    async Task<Kept> Read(Message m, FilePath folder, Message ended)
    {
        var write = Writes(m);
        if (repositories is null) throw new Unread("This platform reads no repository itself.");
        try { return new Repository(await Task.Run(() => repositories.Open(folder)).ConfigureAwait(false), write, table, ended); }
        catch (Exception e) { throw new Unread(e.Message); }
    }

    Kept Watch(Message m, FilePath folder, Message ended)
    {
        var most = Whole(m, HalProtocol.AttrNames.Most, int.MaxValue) is { } n && n >= 1 ? (int)n : throw new ArgumentException("most is a whole number, one or more");
        return new Watched(files.Watch(folder, most), folder, table, ended);
    }

    /// <summary>A lease or a watch as the table holds it. It ends once, leaving the table once released, a repeated end returning the first's task so the
    /// stop waits for an end in progress; and its end is told only once its open's answer was accepted, so the record holds the done before the end; one
    /// whose answer reached no one is forgotten untold. A start keeps the same rule in its `Reply.After`, awaiting its tree's one source of an end, the
    /// platform's `Exited`, once the answer is accepted; a lease's or a watch's end comes from many (its holder, its consumer's end, the stop, the watch's
    /// reader) at any time, so it is kept here beside the acceptance and told by whichever of the two comes second.</summary>
    internal abstract class Kept(Table table, Message ended) : IAsyncDisposable
    {
        readonly object gate = new();
        (LeaseOrWatchEnd How, string? Why)? end;
        Task? ending;
        bool? accepted;

        public string Name => ended.Subject;

        protected bool Over
        {
            get { lock (gate) return end is not null; }
        }

        /// <summary>What goes beside the open's reply, its holder's to dispose.</summary>
        public abstract IDisposable Hand();

        public Task End(LeaseOrWatchEnd how, string? why = null)
        {
            lock (gate)
            {
                var tell = accepted == true;
                if (ending is null) (end, ending) = ((how, why), Task.Run(() => Ending(how, why, tell)));   // off the lock and off any caller's context
                return ending;
            }
        }

        async Task Ending(LeaseOrWatchEnd how, string? why, bool tell)
        {
            try { await Close().ConfigureAwait(false); }
            catch (Exception) { }   // a watch's failed release is its own
            table.Leave(Name, this);
            if (tell) await Tell(how, why).ConfigureAwait(false);
        }

        public async Task Answered(bool accepted)
        {
            (LeaseOrWatchEnd How, string? Why)? over;
            Task? closing;
            lock (gate) (this.accepted, over, closing) = (accepted, end, ending);
            if (!accepted) await End(LeaseOrWatchEnd.HolderEnded).ConfigureAwait(false);
            else if (over is { } e)
            {
                await closing!.ConfigureAwait(false);   // told after its release, as an end after the answer is
                await Tell(e.How, e.Why).ConfigureAwait(false);
            }
        }

        /// <summary>The table's: its holder ended, or Daoris stops.</summary>
        ValueTask IAsyncDisposable.DisposeAsync() => new(End(LeaseOrWatchEnd.HolderEnded));

        protected virtual ValueTask Close() => ValueTask.CompletedTask;

        Task Tell(LeaseOrWatchEnd how, string? why) => table.Say(ended with { Attrs = ended.Attrs.With(HalProtocol.AttrNames.End, how.ToString()), Text = why });
    }

    /// <summary>A lease's uses, each on a path under its folder; a use in flight as it ends finishes.</summary>
    sealed class Leased(IFiles files, FilePath folder, bool write, Table table, Message ended) : Kept(table, ended), ILease
    {
        public override IDisposable Hand() => this;

        public ValueTask<byte[]?> ReadAsync(string path, CancellationToken ct = default) => Use(path, false, at => files.ReadAsync(at, ct));

        public ValueTask<Stream> OpenReadAsync(string path) => Use(path, false, at => new ValueTask<Stream>(files.OpenRead(at)));

        public ValueTask<FileEntry?> StatAsync(string path) =>
            Use<FileEntry?>(path, false, async at => await files.StatAsync(at).ConfigureAwait(false) is { } e ? Files.Of(e) : null);

        public async ValueTask<IReadOnlyList<(string Path, FileEntry Entry)>> ListAsync(string path = "", int most = int.MaxValue) =>
            await Use(path, false, async at => (await files.ListAsync(at).Take(most).ToListAsync().ConfigureAwait(false)).Select(e => (e.Path.RelativeTo(folder), Files.Of(e))).ToList())
                .ConfigureAwait(false);

        public ValueTask WriteWholeAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct = default) =>
            Use(path, true, at => files.WriteWholeAsync(at, content, ct));

        public ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(string path, IReadOnlyDictionary<string, string> says) =>
            Use(path, true, at => files.TryHoldAsync(at, says));

        public ValueTask CreateFolderAsync(string path = "") => Use(path, true, files.CreateFolderAsync);

        public void Dispose() => _ = End(LeaseOrWatchEnd.LetGo);

        async ValueTask Use(string path, bool changes, Func<FilePath, ValueTask> act) =>
            await Use(path, changes, async at =>
            {
                await act(at).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);

        async ValueTask<T> Use<T>(string path, bool changes, Func<FilePath, ValueTask<T>> act)
        {
            if (Over) throw new HalFault(Fault.Ended, $"the lease {Name} ended");
            if (changes && !write) throw new HalFault(Fault.Denied, $"the lease {Name} only looks");
            try { return await act(path.Length == 0 ? folder : folder / path).ConfigureAwait(false); }
            catch (ArgumentException e) { throw new HalFault(Fault.BadName, e.Message); }
            catch (FileFault f) { throw new HalFault(Enum.Parse<Fault>(f.Kind.ToString()), f.Message); }
        }
    }

    /// <summary>A watch: the platform's channel mapped as its holder reads it, no pump, so `most` stays the one bound, each path under the folder as a
    /// lease's are. The reader that meets the platform's end ends it, told Failed with the platform's reason.</summary>
    sealed class Watched(IWatch watch, FilePath folder, Table table, Message ended) : Kept(table, ended)
    {
        public override IDisposable Hand() => new FolderWatch(Name, Changes(), Ready(), () => _ = End(LeaseOrWatchEnd.LetGo));

        async Task Ready()
        {
            try { await watch.Ready.ConfigureAwait(false); }
            catch (FileFault why)
            {
                await End(LeaseOrWatchEnd.Failed, why.Message).ConfigureAwait(false);
                throw new HalFault(Enum.Parse<Fault>(why.Kind.ToString()), why.Message);
            }
        }

        async IAsyncEnumerable<FolderChange> Changes([EnumeratorCancellation] CancellationToken ct = default)
        {
            await foreach (var change in watch.Changes.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if (change is Change.Ended { Why: var why })
                {
                    await End(LeaseOrWatchEnd.Failed, why.Message).ConfigureAwait(false);
                    yield break;
                }
                yield return change is Change.Touched t ? new(t.Path.RelativeTo(folder), false) : new(((Change.Rescan)change).Folder.RelativeTo(folder), true);
            }
        }

        protected override ValueTask Close() => watch.DisposeAsync();
    }
}
