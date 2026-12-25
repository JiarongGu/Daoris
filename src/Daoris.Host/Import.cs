using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using Entry = Daoris.Hal.Entry;

namespace Daoris.Host;

/// <summary>Why nothing was imported, for the person to read.</summary>
public sealed class ImportException(Words why) : InvalidOperationException(why.Key)
{
    public Words Why => why;
}

/// <summary>Brings an earlier home into a new folder and leaves the earlier one as it is (note 227). It runs once, because the person asked for it, and with neither home open. Everything in the
/// home is copied. Its record is written anew in this build's shape, naming the new places, and every checkout of unfinished work gets a second one of its own in the
/// person's repository. What does not come along is named. Until all of it is there the new folder does not open, and what fails on the way is taken back.</summary>
sealed class Import(Home from, Home to, TimeProvider clock, Catalogue language, Action<Words> said, CancellationToken quit, string next = "import.next")
{
    const string Record = Home.Record, Log = "-wal", Copies = "copies", Stage = "import", Account = Home.Account;
    // Past this a file is copied unread. Nothing Daoris or a provider's program keeps as settings is near it.
    const long Largest = 64 << 20;
    static readonly TimeSpan Lease = TimeSpan.FromMinutes(10), Retry = TimeSpan.FromMilliseconds(100);

    readonly IPlatform platform = from.Platform;
    readonly IFiles files = from.Platform.Files;
    readonly StringComparer folders = from.Platform.Paths.FolderComparer;
    readonly ConcurrentQueue<Words> left = [];
    readonly List<(Entry Link, FilePath At)> links = [];
    readonly List<(string Repository, string Branch, string Path)> made = [];
    long count, bytes;
    // Where things are now. The ids and branches that are new are known once every copy has its own.
    Relocation places = null!;

    static Words Say(string key, params (string Name, string Value)[] given) => new(key, given.ToDictionary(g => g.Name, g => g.Value));
    void Leave(string key, params (string Name, string Value)[] given) => left.Enqueue(Say(key, given));
    string Shown(FilePath path) => platform.Paths.ToSystem(path);
    string Shown(string path) => Shown(FilePath.Parse(path));

    public async Task<IReadOnlyList<Words>> RunAsync()
    {
        if (await files.StatAsync(from.Path / Record).ConfigureAwait(false) is not { Kind: EntryKind.File }) throw new ImportException(Say("import.none", ("folder", from.Folder)));
        var (there, here) = (await RealAsync(from.Path).ConfigureAwait(false), await RealAsync(to.Path).ConfigureAwait(false));
        if (there.RelativeTo(here, folders) is not null || here.RelativeTo(there, folders) is not null) throw new ImportException(Say("import.within"));
        // One that was cut off here says itself what to do, unless it is still at work.
        if (await files.StatAsync(to.Path / Home.Unfinished).ConfigureAwait(false) is not null)
            using (await HoldAsync(to).ConfigureAwait(false)) await to.CheckCompleteAsync().ConfigureAwait(false);
        // Even a file named host.lock belongs to whoever kept it there until we know this is an empty folder.
        var known = await files.StatAsync(to.Path).ConfigureAwait(false);
        if (known is { Kind: EntryKind.File } || known is not null && await files.ListAsync(to.Path).AnyAsync(quit).ConfigureAwait(false))
            throw new ImportException(Say("import.taken", ("folder", to.Folder)));

        using var kept = await HoldAsync(from).ConfigureAwait(false);
        await from.CheckCompleteAsync().ConfigureAwait(false);

        // Check under the hold. Another import could have finished while we were getting it.
        await using var git = new Repositories(platform, clock);
        var hold = await HoldAsync(to).ConfigureAwait(false);
        try
        {
            if (await files.ListAsync(to.Path).AnyAsync(entry => entry.Path.Name != Home.Lock, quit).ConfigureAwait(false))
                throw new ImportException(Say("import.taken", ("folder", to.Folder)));
        }
        catch { hold.Dispose(); throw; }
        try
        {
            await MarkAsync().ConfigureAwait(false);
            var account = await BringAsync(there, git).ConfigureAwait(false);
            // It begins with where all of it came from, before any words. By that a start knows it for the home it goes on from.
            string[] lines = [from.Folder, .. await from.SourcesAsync().ConfigureAwait(false), "", .. account.Select(language.Say)];
            await files.WriteWholeAsync(to.Path / Account, Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, lines) + Environment.NewLine), quit).ConfigureAwait(false);
            await files.DeleteAsync(to.Path / Home.Unfinished, ct: CancellationToken.None).ConfigureAwait(false);
            hold.Dispose();
            return account;
        }
        catch
        {
            foreach (var copy in await git.TakeBackAsync().ConfigureAwait(false))
                said(Say("import.remains", ("repository", Shown(copy.Repository)), ("branch", copy.Branch ?? copy.Commit), ("path", Shown(copy.Path))));
            hold.Dispose();
            // The file that keeps it from opening is still there if another program holds something of it.
            try { await files.DeleteAsync(to.Path, tree: true).ConfigureAwait(false); }
            catch (FileFault) { said(Say("import.unfinished", ("file", to.File(Home.Unfinished)))); }
            throw;
        }
    }

    static async Task<IDisposable> HoldAsync(Home home)
    {
        try { return await home.HoldAsync().ConfigureAwait(false); }
        catch (IOException e) when (e is not FileFault) { throw new ImportException(Say("import.held", ("folder", home.Folder))); }
    }

    async Task<FilePath> RealAsync(FilePath path) => await files.StatAsync(path).ConfigureAwait(false) is { } there ? there.Resolved ?? path
        : path.Parent is { } parent ? await RealAsync(parent).ConfigureAwait(false) / path.Name : path;

    // Should the machine stop in the middle, this keeps the folder from opening as an empty home and says what was made outside it.
    ValueTask MarkAsync() => files.WriteWholeAsync(to.Path / Home.Unfinished, Encoding.UTF8.GetBytes(string.Concat(made.Select(m => $"{m.Repository}\t{m.Branch}\t{m.Path}\n"))), quit);

    async Task<IReadOnlyList<Words>> BringAsync(FilePath real, Repositories git)
    {
        // The earlier record is read from a copy. Opening it where it is would write beside it.
        await files.CreateFolderAsync(to.Path / Stage).ConfigureAwait(false);
        foreach (var part in new[] { "", Log })
            if (await files.StatAsync(from.Path / (Record + part)).ConfigureAwait(false) is not null)
                await files.CopyAsync(from.Path / (Record + part), to.Path / Stage / ("earlier.db" + part), quit).ConfigureAwait(false);
        using var earlier = Open(to.File($"{Stage}/earlier.db"));
        Read(earlier);
        string[] told = [.. CopiesService.Member.Publications, RuntimeProtocol.Requested];
        Message[] facts = [.. earlier.Broadcasts(0, long.MaxValue).Where(f => told.Contains(f.Kind)).Select(f => earlier.Get(f.Seq)!.Message)];
        SessionFact.Requested[] starts = [.. facts.Where(f => f.Kind == RuntimeProtocol.Requested).Select(SessionFact.Read).Cast<SessionFact.Requested>()];
        var copies = CopiesService.Left(facts);

        // The folder can have been moved or copied since. What the record calls the home is then another name for it.
        var homes = HomesOf(real, starts, copies);
        foreach (var other in homes.Where(h => !folders.Equals(h.Text, from.Path.Text) && !folders.Equals(h.Text, real.Text)))
            if (await files.StatAsync(other / Home.Lock).ConfigureAwait(false) is not null) Leave("import.live", ("folder", Shown(other)));
        var beside = await BesideAsync(homes).ConfigureAwait(false);
        var (names, branches) = (new Dictionary<string, string>(), new Dictionary<string, string>());
        Relocation Leading(FilePath home, IEnumerable<string>? words = null) => new(homes, home, folders.Equals("a", "A"), beside, names, branches, words);
        places = Leading(to.Path);

        said(Say("import.files"));
        await foreach (var entry in files.ListAsync(from.Path).WithCancellation(quit).ConfigureAwait(false))
        {
            var name = entry.Path.Name;
            if (entry.Link) links.Add((entry, to.Path / name));
            else if (name == "webview2") await PageAsync(entry.Path).ConfigureAwait(false);
            // What a program of the person's or a setting names is read by path. All else is somebody's words or work, and stays as it was given.
            else if (entry.Kind == EntryKind.Folder && name != Copies) await TreeAsync(entry.Path, to.Path / name, rewrite: name is Scope.Folder or "accounts" or "plugins").ConfigureAwait(false);
            else if (entry.Kind == EntryKind.File && name is not (Record or Record + Log or Record + "-shm" or Home.Lock or Home.Unfinished or Account)) await FileAsync(entry, to.Path / name, false).ConfigureAwait(false);
        }

        if (copies.Count > 0) said(Say("import.copies"));
        var (gone, identities, brought) = (new List<LeftCopy>(), new List<(string Was, FilePath At)>(), new HashSet<string>(StringComparer.Ordinal));
        var back = Leading(from.Path);
        foreach (var copy in copies)
        {
            var lease = copy.Copy;
            if (!copy.Goes) { gone.Add(copy); continue; }
            // One with a repository of WSL lies there, in a folder every home on this machine shares. Its second lies beside it, and this home clears that one alone.
            var first = FilePath.Parse(lease.Path);
            var here = Above(lease.Path, Copies) is { } home && homes.Any(h => folders.Equals(h.Text, home.Text));
            var folder = here ? from.Path / Copies / lease.Id : first;
            // One on its way out was moved aside first, and what was not saved of it is still there.
            if (await files.StatAsync(folder).ConfigureAwait(false) is null) folder = folder.Parent!.Value / (lease.Id + ".trash");
            if (await files.StatAsync(folder).ConfigureAwait(false) is null)
            {
                if (copy.Held) throw new ImportException(Say("import.missing", ("path", Shown(first)), ("task", lease.Task)));
                gone.Add(copy);
                continue;
            }
            var second = lease with { Id = Guid.NewGuid().ToString("N"), Repository = places.Text(lease.Repository) };
            second = second with { Path = ((here ? to.Path / Copies : first.Parent!.Value) / second.Id).Text };
            Exception Lost(Exception why) => new ImportException(Say("import.checkout", ("path", Shown(folder)), ("task", lease.Task), ("reason", why.Message)));
            if (lease.Repository.Length > 0)
            {
                try { second = await git.RegisterAsync(lease, back.Text(CheckoutCarrier.RegistrationOf(lease)), second, quit).ConfigureAwait(false); }
                catch (Exception e) when (Fails(e))
                {
                    // A task cannot go on in files Git does not know, so without its checkout nothing is imported. What a task has given back is nobody's work any more, and stays.
                    if (copy.Held) throw Lost(e);
                    gone.Add(copy);
                    if (!here) Leave("import.left", ("path", Shown(folder)));
                    continue;
                }
                if (lease.Branch is { } branch) branches[branch] = second.Branch!;
                made.Add((second.Repository, second.Branch ?? second.Commit, second.Path));
                await MarkAsync().ConfigureAwait(false);
            }
            try
            {
                if (here || !await git.BringThereAsync(folder.Name, second, quit).ConfigureAwait(false))
                    await TreeAsync(folder, FilePath.Parse(second.Path), rewrite: false, except: ".git").ConfigureAwait(false);
            }
            catch (Exception e) when (Fails(e)) { throw Lost(e); }
            names[lease.Id] = second.Id;
            if (here) brought.Add(folder.Name);
            if (copy.Identity is { } was) identities.Add((was, FilePath.Parse(second.Path)));
        }
        if (await files.StatAsync(from.Path / Copies).ConfigureAwait(false) is not null)
            await foreach (var entry in files.ListAsync(from.Path / Copies).WithCancellation(quit).ConfigureAwait(false))
                if (entry is { Kind: EntryKind.Folder, Link: false } && !brought.Contains(entry.Path.Name)) Leave("import.left", ("path", Shown(entry.Path)));

        // The record knows a folder by its identity too, and a copy has another.
        places = Leading(to.Path);
        foreach (var start in starts)
            if (start.FolderIdentity is { } was && places.Text(start.Folder) is var now && now != start.Folder) identities.Add((was, FilePath.Parse(now)));
        foreach (var (was, at) in identities.DistinctBy(i => i.Was))
            if (await files.StatAsync(at).ConfigureAwait(false) is { Identity: { } now }) names[was] = now;
        places = Leading(to.Path);
        var words = await WordsAsync(earlier).ConfigureAwait(false);
        foreach (var (link, at) in links) await LinkAsync(link, at).ConfigureAwait(false);

        said(Say("import.record"));
        // A maker's program goes on in a conversation of its own, which knows the earlier folder. Where the folder is another one now, the next run reads what the record holds instead.
        var moved = starts.Where(s => places.Text(s.Folder) != s.Folder).Select(s => s.Session).ToHashSet();
        if (words.Count > 0) places = Leading(to.Path, words);
        earlier.ImportInto(to.File($"{Stage}/{Record}"), (kind, subject, text) => places.Text(kind == RuntimeProtocol.RunOpened && moved.Contains(subject) ? Unmarked(text) : text), clock.GetUtcNow(),
            [.. gone.Select(CopiesService.Forgotten).Select(word => (CopiesService.Member.Name, word with { Body = places.Text(word.Body) }))]);
        foreach (var part in new[] { Log, "" })
            if (await files.StatAsync(to.Path / Stage / (Record + part)).ConfigureAwait(false) is not null)
                await files.MoveAsync(to.Path / Stage / (Record + part), to.Path / (Record + part)).ConfigureAwait(false);
        earlier.Dispose();
        await files.DeleteAsync(to.Path / Stage, tree: true, quit).ConfigureAwait(false);

        return [Say("import.done", ("home", to.Folder), ("conversations", $"{starts.Count(s => s is { Parent: null, Lease: null })}"), ("files", $"{count}"), ("size", $"{bytes / (1 << 20)}")),
            .. made.Select(m => Say("import.made", ("repository", Shown(m.Repository)), ("branch", m.Branch), ("path", Shown(m.Path)))), .. left, Say(next, ("home", to.Folder), ("earlier", from.Folder), ("file", to.File(Account)))];
    }

    static SqliteStore Open(string path)
    {
        try { return SqliteStore.Earlier(path); }
        catch (InvalidOperationException e) { throw new ImportException(Say("import.version", ("reason", e.Message))); }
    }

    /// <summary>Reads all of the record as the window does at every start. The versions differ in what a fact says too, and one this build cannot read would keep the new home from opening.</summary>
    void Read(SqliteStore earlier)
    {
        using var views = new ViewService(earlier.Broadcasts, clock, original: earlier.Get);
        var kinds = views.Watch.Kinds.ToHashSet(StringComparer.Ordinal);
        foreach (var (pos, seq, kind) in earlier.Broadcasts(0, long.MaxValue).Where(f => kinds.Contains(f.Kind)))
        {
            quit.ThrowIfCancellationRequested();
            try { views.Watch.Row(new(earlier.Get(seq)!, pos, 0, 1, null, false, default, false)); }
            catch (Exception e) { throw new ImportException(Say("import.version", ("reason", $"{kind} ({seq}): {e.Message}"))); }
        }
    }

    static bool Fails(Exception e) => e is IOException or HalFault or ArgumentException;

    // The folder that holds the one a kind of Daoris's own folders lies in.
    static FilePath? Above(string folder, string kind) => FilePath.Parse(folder).Parent is { } within && within.Name == kind ? within.Parent : null;

    /// <summary>Every name the home went by: where it is, and where its record says that its own folders are. The checkouts of a repository of WSL lie there in a folder that looks like a
    /// home named `.daoris`. A home can have that very name, so one is known by its place and its conversations first, and only then by the system that keeps it.</summary>
    FilePath[] HomesOf(FilePath real, IReadOnlyList<SessionFact.Requested> starts, IReadOnlyList<LeftCopy> copies)
    {
        var homes = new List<FilePath> { from.Path };
        void Add(FilePath home) { if (!homes.Any(h => folders.Equals(h.Text, home.Text))) homes.Add(home); }
        Add(real);
        foreach (var start in starts.Where(s => s.Own))
            if (Above(start.Folder, RuntimeService.Conversations) is { } home) Add(home);
        foreach (var folder in starts.Where(s => s.Checkout is not null).Select(s => s.Folder).Concat(copies.Select(c => c.Copy.Path)))
            if (Above(folder, Copies) is { } home && (home.Name != ".daoris" || platform.Paths.NativeSite(home.Text) is null)) Add(home);
        return [.. homes];
    }

    /// <summary>The lines in which the person says something about what is the earlier home's. Told to clear the old folder, nobody was told to clear this one, so a line stays as it was
    /// said wherever it is quoted. One that is only a path means the thing itself, and follows it.</summary>
    async Task<IReadOnlyList<string>> WordsAsync(SqliteStore earlier)
    {
        var lines = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (_, seq, kind) in earlier.Broadcasts(0, long.MaxValue))
        {
            if (!kind.StartsWith("act.", StringComparison.Ordinal) && !kind.StartsWith("session.", StringComparison.Ordinal)) continue;
            quit.ThrowIfCancellationRequested();
            // Every press carries the seat it was made at, and nothing else does that asks for something.
            if (earlier.Get(seq)!.Message is not { Request: true } said || said.Attrs[Configuration.Services.SeatAttr] is null) continue;
            foreach (var line in Sayings(said.Body).Append(said.Text ?? "").SelectMany(text => text.Split('\n')).Select(line => line.Trim()))
                if (places.Speaks(line)) lines.Add(line);
        }
        var words = new List<string>();
        foreach (var line in lines)
        {
            // A path can have spaces in it.
            try { if (await files.StatAsync(platform.Paths.FromSystem(line)).ConfigureAwait(false) is not null) continue; }
            catch (Exception e) when (e is ArgumentException or FileFault) { }
            words.Add(line);
        }
        return words;
    }

    /// <summary>The texts of a press: its words, or each text in the fields it was made with.</summary>
    static IEnumerable<string> Sayings(string body)
    {
        if (!body.StartsWith('{') && !body.StartsWith('[')) return [body];
        try { return Texts(JsonNode.Parse(body)); }
        catch (System.Text.Json.JsonException) { return [body]; }

        static List<string> Texts(JsonNode? at)
        {
            var all = new List<string>();
            if (at is JsonObject fields) foreach (var (_, value) in fields) all.AddRange(Texts(value));
            else if (at is JsonArray list) foreach (var value in list) all.AddRange(Texts(value));
            else if (at is JsonValue one && one.TryGetValue<string>(out var text)) all.Add(text);
            return all;
        }
    }

    async Task<string[]> BesideAsync(IEnumerable<FilePath> homes)
    {
        var found = new HashSet<string>(folders);
        foreach (var parent in homes.Select(h => h.Parent).OfType<FilePath>().Distinct())
            try { await foreach (var entry in files.ListAsync(parent).WithCancellation(quit).ConfigureAwait(false)) if (homes.Any(h => entry.Path.Name.StartsWith(h.Name, StringComparison.OrdinalIgnoreCase))) found.Add(entry.Path.Name); }
            catch (FileFault) { }   // the folder it once was in is gone
        return [.. found];
    }

    async Task TreeAsync(FilePath at, FilePath target, bool rewrite, string? except = null)
    {
        await files.CreateFolderAsync(target).ConfigureAwait(false);
        var entries = await files.ListAsync(at).Where(e => e.Path.Name != except).ToListAsync(quit).ConfigureAwait(false);
        links.AddRange(entries.Where(e => e.Link).Select(e => (e, target / e.Path.Name)));
        await Parallel.ForEachAsync(entries.Where(e => e is { Kind: EntryKind.File, Link: false }), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = quit },
            (file, _) => FileAsync(file, target / file.Path.Name, rewrite)).ConfigureAwait(false);
        foreach (var folder in entries.Where(e => e is { Kind: EntryKind.Folder, Link: false }))
            // A repository made in the home comes along whole. The checkouts it lists are the earlier home's, and this one has its own.
            if (!(at is { Name: "worktrees", Parent.Name: ".git" } && await files.ReadAsync(folder.Path / "locked", quit).ConfigureAwait(false) is { } reason
                && Encoding.UTF8.GetString(reason).StartsWith("daoris/", StringComparison.Ordinal)))
                await TreeAsync(folder.Path, target / folder.Path.Name, rewrite).ConfigureAwait(false);
    }

    async ValueTask FileAsync(Entry file, FilePath target, bool rewrite)
    {
        Interlocked.Increment(ref count);
        Interlocked.Add(ref bytes, file.Length);
        // By these two a checkout and its repository find each other.
        var checkout = file.Path.Name == ".git";
        if ((rewrite || checkout || file.Path is { Name: "gitdir", Parent.Parent.Name: "worktrees" }) && file.Length <= Largest)
        {
            var content = await files.ReadAsync(file.Path, quit).ConfigureAwait(false) ?? throw new IOException($"{file.Path} is gone.");
            if (TextOf(content) is not { } text)
            {
                if (places.Names(Encoding.Latin1.GetString(content))) Leave("import.unread", ("path", Shown(target)));
            }
            else if (places.Text(text) is var now && now != text)
            {
                await files.WriteWholeAsync(target, Encoding.UTF8.GetBytes(now), quit).ConfigureAwait(false);
                return;
            }
            // Somebody made a checkout of another repository here. Both folders now name one registration, and only the first is known there.
            else if (checkout && text.StartsWith("gitdir: ", StringComparison.Ordinal) && Path.IsPathRooted(text["gitdir: ".Length..].Trim())) Leave("import.nested", ("path", Shown(target)));
        }
        else if (rewrite) Leave("import.unread", ("path", Shown(target)));
        await files.CopyAsync(file.Path, target, quit).ConfigureAwait(false);
    }

    static string? TextOf(byte[] content)
    {
        if (content.AsSpan().Contains((byte)0)) return null;
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content); }
        catch (DecoderFallbackException) { return null; }
    }

    async Task LinkAsync(Entry link, FilePath at)
    {
        try
        {
            if (link.Kind == EntryKind.Folder && await files.StatAsync(link.Path).ConfigureAwait(false) is { Resolved: { } leads })
            {
                await files.LinkFolderAsync(at, places.Path(leads)).ConfigureAwait(false);
                return;
            }
        }
        catch (FileFault) { }
        Leave("import.link", ("path", Shown(link.Path)));
    }

    /// <summary>What the page keeps for itself: words not sent yet and how the window looks. The rest of its folder the page makes anew.</summary>
    async Task PageAsync(FilePath folder)
    {
        const string kept = "EBWebView/Default/Local Storage";
        if (await files.StatAsync(folder / kept).ConfigureAwait(false) is null) return;
        try { await TreeAsync(folder / kept, to.Path / folder.Name / kept, rewrite: false).ConfigureAwait(false); }
        catch (FileFault e) { Leave("import.page", ("reason", e.Message)); }
    }

    static string Unmarked(string text)
    {
        if (!text.StartsWith('{') || JsonNode.Parse(text) is not JsonObject opened || !opened.ContainsKey("mark")) return text;
        opened["mark"] = null;
        return opened.ToJsonString();
    }

    /// <summary>The person's repositories, over the services a start runs them with and a record that is gone with this.</summary>
    sealed class Repositories(IPlatform platform, TimeProvider clock) : IAsyncDisposable
    {
        readonly SqliteStore store = new(":memory:");
        readonly List<CopyLease> made = [];
        Microkernel? kernel;
        IReadOnlyDictionary<string, Handle> members = null!;
        Task running = Task.CompletedTask;
        CheckoutCarrier carrier = null!;

        public async Task<CopyLease> RegisterAsync(CopyLease copy, string registered, CopyLease second, CancellationToken ct)
        {
            if (kernel is null)
            {
                kernel = Microkernel.Open(store, clock, Wiring.Core.Charter, Retry, Lease);
                members = Wiring.Core.Attach(kernel);
                running = (await HalService.OpenAsync(members[HalService.Member.Name], platform.Files, platform.Processes, platform.Load, 4, Lease, clock, ct, platform.Repositories,
                    () => platform.ProgramEnvironment).ConfigureAwait(false)).RunAsync();
                carrier = new(members[CopiesService.Member.Name], clock, Lease, platform.Paths.Portable, platform.Paths.NativeSite);
            }
            second = await carrier.RegisterAsync(copy, registered, second, ct).ConfigureAwait(false);
            made.Add(second);
            return second;
        }

        /// <summary>Has the system that keeps both checkouts bring the files. False where that is this one.</summary>
        public Task<bool> BringThereAsync(string folder, CopyLease second, CancellationToken ct) => carrier.BringThereAsync(folder, second, ct);

        /// <summary>Removes every checkout made here, with its branch, and gives those that would not go.</summary>
        public async Task<IReadOnlyList<CopyLease>> TakeBackAsync()
        {
            var remain = new List<CopyLease>();
            foreach (var copy in made)
                try { await carrier.ForgetAsync(copy, CancellationToken.None).ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or HalFault) { remain.Add(copy); }
            return remain;
        }

        public async ValueTask DisposeAsync()
        {
            if (kernel is not null)
            {
                await members[HalService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await running.ConfigureAwait(false);
                await kernel.DisposeAsync().ConfigureAwait(false);
            }
            store.Dispose();
        }
    }
}
