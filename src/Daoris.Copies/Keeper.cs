using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>What a row shows of a slot or of a take waiting for one.</summary>
internal sealed record SlotView(int N, string? Branch, bool Held, DateTimeOffset Since, Words? Refused, string Path = "", string? Base = null, bool Making = false);
internal sealed record WaitView(long Id, string Branch, Words Reason, int Place, DateTimeOffset Since, DateTimeOffset Deadline);

/// <summary>The one keeper of a repository's slots: it takes, resets, saves, returns and removes, one act at a time (the gate), and makes a new
/// slot outside the gate, one make at a time (the number reserved under the gate, the slot leased under it again), so a make's clone blocks no other
/// call. A take that finds no free slot while a make runs waits for it, and asks the scheduler only once it has ended, so the disk it reads already
/// holds that slot. Its queue is its own: a take that finds a waiter ahead of it waits behind, first asked first served; a restart ends every wait, and
/// each caller asks again. Every act writes its intent and its end to the repository's fact log, and the first use after a start
/// reconciles the slots with the log and the disk.</summary>
internal sealed class Keeper : IDisposable
{
    const string Stranger = "stranger", Unusable = "unusable";   // a folder not ours, and one a removal could not finish: neither is ever handed out
    const string Making = "making";   // a new slot reserved under the gate and made outside it: no take picks it and no lease names it (it has a row, *Making a copy*)

    sealed class Slot(int n, DateTimeOffset since)
    {
        public int N = n;
        public string? Lease;
        public string? Branch;
        public string? Holder;   // who took it, in this process: a holder that takes the same branch again is given it, not a second slot
        public string? Base;   // what the copy was cut from (null: not known, or the branch itself)
        public DateTimeOffset Since = since;
        public Words? Refused;
    }

    sealed class Waiter(long id, CopyRequest request, DateTimeOffset since)
    {
        public long Id = id;
        public CopyRequest Request = request;
        public DateTimeOffset Since = since;
        public TaskCompletionSource Signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    readonly RepoId repo;
    readonly CopiesOptions options;
    readonly Scheduler scheduler;
    readonly TimeProvider clock;
    readonly string main;
    readonly Lazy<Task<long>> treeSize;   // the repository's own working tree, measured once: what a copy never measured is judged at
    readonly string folder;
    readonly FactLog<SlotFact> log;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly object sync = new();
    readonly SortedDictionary<int, Slot> slots = [];
    readonly List<Waiter> queue = [];
    bool started;
    FileStream? keeping;   // the repository-wide OS lock, held for the keeper's life
    long waiterIds;

    public Keeper(RepoId repo, CopiesOptions options, Scheduler scheduler, TimeProvider clock)
    {
        this.repo = repo;
        this.options = options;
        this.scheduler = scheduler;
        this.clock = clock;
        main = options.Locate(repo);
        treeSize = new(() => Task.Run(() => Size(main)));
        folder = Path.Combine(options.Root, repo.Value);
        log = new FactLog<SlotFact>(Path.Combine(options.State, repo.Value), "slots", clock);
    }

    public string Name => repo.Value;
    public event Action? Changed;

    string PathOf(int n) => Path.Combine(folder, $"k-{n}");
    static string NameOf(int n) => $"k-{n}";

    public (IReadOnlyList<SlotView> Slots, IReadOnlyList<WaitView> Waits) View()
    {
        lock (sync)
            return ([.. slots.Values.Select(s => new SlotView(s.N, s.Branch, s.Lease is not null, s.Since, s.Refused, PathOf(s.N), s.Base, s.Lease == Making))],
                [.. queue.Select((w, i) => new WaitView(w.Id, w.Request.Branch, scheduler.Wait(AdmissionRequest.Copy, w.Request.Holder)?.Why ?? CopyWords.Say(CopyWords.WaitsAhead), i + 1, w.Since, w.Since + options.Patience))]);
    }

    /// <summary>What a held copy holds against its base (see <see cref="CopyChanges"/>), read from its folder; nothing where git cannot say.</summary>
    public CopyChanges.Seen ChangesOf(SlotView slot) => CopyChanges.Read(slot.Path, main, slot.Base);

    /// <summary>A slot's folder, for the desktop to open for root: it goes to the opener and never into a row.</summary>
    public string FolderOf(int n) { lock (sync) return slots.ContainsKey(n) ? PathOf(n) : throw CopyWords.Refuse("no such copy", CopyWords.RefusedRow, ("id", NameOf(n))); }

    public Task StartAsync(CancellationToken ct) => Locked(() => 0, ct);

    // ---- the acts ----

    public async Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct)
    {
        Waiter? me = null;
        Task<AdmissionLease>? admitting = null;   // asked of the scheduler once this take is next and no slot is free: only a new slot is admitted
        AdmissionLease? admission = null;
        Slot? fresh = null;   // a new slot reserved for this take: made outside the gate, then leased under it
        using var withdrawn = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            while (true)
            {
                Task signal;
                await gate.WaitAsync(ct);
                try
                {
                    var turn = false;
                    lock (sync) turn = queue.Count == 0 || queue[0] == me;
                    if (turn)
                    {
                        CopyLease? lease = null;
                        await Task.Run(() => { Start(); (lease, fresh) = TryTake(request, admission); }, CancellationToken.None);
                        if (lease is not null || fresh is not null)
                        {
                            lock (sync) { if (me is not null) queue.Remove(me); }
                            WakeAll();   // the next take is judged on its own: the slot reserved is already this one's
                            if (lease is not null) return lease;
                            break;   // the gate is let go below, and the slot is made without it
                        }
                    }
                    lock (sync)
                    {
                        if (me is null) { me = new Waiter(++waiterIds, request, clock.GetUtcNow()); queue.Add(me); }
                        me.Signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        signal = me.Signal.Task;
                    }
                    if (turn && admitting is null && !MakingNow()) admitting = scheduler.TakeAsync(SlotAsk(request, me.Since, await treeSize.Value), withdrawn.Token);
                }
                finally { gate.Release(); }
                Changed?.Invoke();
                await Task.WhenAny(signal, admitting ?? signal).WaitAsync(ct);
                if (admitting is { IsCompleted: true } && admission is null) admission = await Admitted(admitting);
            }
            return await Fresh(request, fresh!, admission!);
        }
        catch
        {
            if (me is not null) { lock (sync) queue.Remove(me); WakeAll(); }
            throw;
        }
        finally
        {
            withdrawn.Cancel();
            if (admitting is { IsCompletedSuccessfully: true }) await admitting.Result.DisposeAsync();
            Changed?.Invoke();
        }
    }

    /// <summary>The ask for a new slot, counted from the take's own start so a take that waited behind others has no more patience than they had.</summary>
    AdmissionRequest SlotAsk(CopyRequest request, DateTimeOffset since, long treeBytes) =>
        new(AdmissionRequest.Copy, request.Holder, "slot", options.Patience) { Repo = repo.Value, Path = options.Root, Since = since, Estimate = new Cost(0, 0, treeBytes) };

    /// <summary>The admission the scheduler granted, or the refusal as the unit says it: the drive stayed short of the room a copy takes.</summary>
    static async Task<AdmissionLease> Admitted(Task<AdmissionLease> admitting)
    {
        try { return await admitting; }
        catch (Scheduler.Refused e) { throw new CopyRefusedException(e.Reason, "the drive has no room for a new copy"); }
    }

    bool MakingNow() { lock (sync) return slots.Values.Any(s => s.Lease == Making); }

    /// <summary>The git work of a new slot, outside the gate (it may take minutes on a large repository), then the lease under it. A failure frees the reservation
    /// as a failed make always did (the folder removed, the number free again) and the take fails with it.</summary>
    async Task<CopyLease> Fresh(CopyRequest request, Slot slot, AdmissionLease admission)
    {
        try { await Task.Run(() => { options.WhileMaking?.Invoke(slot.N); SlotGit.Make(main, NameOf(slot.N), PathOf(slot.N), request.Base); }, CancellationToken.None); }
        catch
        {
            try { await Locked(() => Discard(slot.N), CancellationToken.None); }
            catch (CopyRefusedException) { lock (sync) slots.Remove(slot.N); }   // the clean-up's own refusal never keeps the slot, nor hides the make's failure
            WakeAll();
            throw;
        }
        admission.Spent(new Cost(0, 0, Size(PathOf(slot.N))));
        admission.Teach();   // the slot made is what the next new slot is judged on
        var lease = await Locked(() =>
        {
            log.Append(new SlotFact("make", slot.N, SlotFact.End));
            return Lease(slot, request);
        }, CancellationToken.None);
        WakeAll();
        return lease;
    }

    public Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct) => Locked(() => SlotGit.HeadOf(PathOf(Held(copy).N)), ct);

    /// <summary>A builder's tool on its held copy: under the gate, so no take, save or return moves the slot meanwhile.</summary>
    public Task<T> OnHeldAsync<T>(CopyLease copy, Func<string, T> act, CancellationToken ct) => Locked(() => act(PathOf(Held(copy).N)), ct);

    public async Task ReturnAsync(CopyLease copy, CancellationToken ct)
    {
        await Locked(() =>
        {
            var slot = Held(copy);
            log.Append(new SlotFact("free", slot.N, SlotFact.Intent));
            try { Settle(slot); }
            catch (CopyRefusedException e) { Refuse(slot, e); throw; }
            log.Append(new SlotFact("free", slot.N, SlotFact.End));
            lock (sync) { slot.Lease = null; slot.Branch = null; slot.Holder = null; slot.Base = null; slot.Refused = null; slot.Since = clock.GetUtcNow(); }
            return 0;
        }, ct);
        WakeAll();
    }

    /// <summary>Removes a free slot, or one a removal left unusable (the row's act); what it holds that no save has is saved first.</summary>
    public async Task RemoveAsync(int n, CancellationToken ct)
    {
        await Locked(() =>
        {
            bool unusable;
            lock (sync)
            {
                if (!slots.TryGetValue(n, out var slot) || slot.Lease is not (null or Unusable)) throw CopyWords.Refuse("only a free copy can be removed", CopyWords.RefusedHeld);
                unusable = slot.Lease == Unusable;
            }
            return Discard(n, whole: !unusable) ? 0 : throw CopyWords.Refuse("the copy's folder could not be removed", CopyWords.RefusedRemove);
        }, ct);
        WakeAll();
    }

    /// <summary>Once a line landed: each named branch and each slot's own (`k-&lt;n&gt;`) that no slot holds goes where <paramref name="landed"/> finds its tip on the
    /// line, and each spare one whatever its tip. Nothing else is touched, nothing unlanded, and no slot: the free ones are kept by the row's remove, and
    /// keep their built files. The named branches that stay are returned.</summary>
    public async Task<IReadOnlyList<string>> TidyAsync(string line, IReadOnlyList<string> branches, IReadOnlyList<string> spare, Func<string, bool> landed, CancellationToken ct)
    {
        var kept = new List<string>();
        await Locked(() =>
        {
            HashSet<string> held;
            lock (sync) held = [.. slots.Values.Select(s => s.Branch).OfType<string>(), .. slots.Values.Where(s => s.Lease == Making).Select(s => NameOf(s.N))];   // a slot being made has its own branch from the first moment
            SlotGit.Guard(() =>
            {
                using var git = SlotGit.OpenTrusted(main);
                foreach (var branch in git.Branches.Where(b => !b.IsRemote && b.FriendlyName != line && !held.Contains(b.FriendlyName)
                    && (branches.Contains(b.FriendlyName) || spare.Contains(b.FriendlyName) || b.FriendlyName.StartsWith("k-", StringComparison.Ordinal) && int.TryParse(b.FriendlyName[2..], out _))).ToList())
                    if (git.Head.CanonicalName != branch.CanonicalName && (spare.Contains(branch.FriendlyName) || landed(branch.Tip.Sha))) git.Branches.Remove(branch);
                    else if (branches.Contains(branch.FriendlyName)) kept.Add(branch.FriendlyName);
                return 0;
            });
            return 0;
        }, ct);
        WakeAll();
        return kept;
    }

    // ---- inside, all under the gate ----

    async Task<T> Locked<T>(Func<T> act, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try { return await Task.Run(() => { Start(); return act(); }, CancellationToken.None); }
        finally { gate.Release(); Changed?.Invoke(); }
    }

    /// <summary>The slot this take is given: the one it holds, a free one, or, where the scheduler has granted <paramref name="admission"/> for it and no make is running, a new number reserved to be made outside the gate; none otherwise.</summary>
    (CopyLease?, Slot?) TryTake(CopyRequest request, AdmissionLease? admission)
    {
        Slot? slot;
        lock (sync)
        {
            if (slots.Values.FirstOrDefault(s => s.Holder == request.Holder && s.Branch == request.Branch && s.Lease is not null) is { } held)
                return (new CopyLease(held.Lease!, repo, request.Branch, PathOf(held.N)), null);   // a take heard again: the slot it holds
            slot = slots.Values.FirstOrDefault(s => s.Lease is null);
        }
        if (slot is not null) return (Lease(slot, request), null);
        return (null, admission is null || MakingNow() ? null : Reserve(request));
    }

    /// <summary>The number of a new slot, taken under the gate and marked so no other take picks it; its folder is made outside the gate.</summary>
    Slot Reserve(CopyRequest request)
    {
        var n = 1;
        while (slots.ContainsKey(n) || Directory.Exists(PathOf(n))) n++;
        log.Append(new SlotFact("make", n, SlotFact.Intent));
        var slot = new Slot(n, clock.GetUtcNow()) { Lease = Making, Branch = request.Branch };
        lock (sync) slots[n] = slot;
        return slot;
    }

    /// <summary>Puts a holder's branch on a slot that is free or just made, and leases it. Under the gate; a slot that fails stays free.</summary>
    CopyLease Lease(Slot slot, CopyRequest request)
    {
        var lease = $"k-{slot.N}:{Guid.NewGuid():N}";
        string? pinned = null;
        log.Append(new SlotFact("take", slot.N, SlotFact.Intent, lease, request.Holder, request.Branch));
        try
        {
            pinned = SlotGit.Switch(PathOf(slot.N), request.Branch, request.Base, clock.GetUtcNow());
            SlotGit.Carry(main, PathOf(slot.N));
            SlotGit.Lock(main, NameOf(slot.N), SlotGit.LockReason);
        }
        catch
        {
            log.Append(new SlotFact("take", slot.N, SlotFact.End));   // the slot stays free
            lock (sync) { if (slot.Lease == Making) slot.Lease = null; }
            throw;
        }
        log.Append(new SlotFact("take", slot.N, SlotFact.End, lease, request.Holder, request.Branch, pinned));   // pinned: what the branch held
        lock (sync) { slot.Lease = lease; slot.Branch = request.Branch; slot.Holder = request.Holder; slot.Base = request.Base == request.Branch ? null : request.Base; slot.Since = clock.GetUtcNow(); slot.Refused = null; }
        return new CopyLease(lease, repo, request.Branch, PathOf(slot.N));
    }

    /// <summary>The bytes of a folder's files, without its `.git` and past no link.</summary>
    static long Size(string folder)
    {
        try { return Sum(new DirectoryInfo(folder)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    static long Sum(DirectoryInfo folder) => folder.EnumerateFiles().Sum(f => f.Length)
        + folder.EnumerateDirectories().Where(d => d.Name != ".git" && !d.Attributes.HasFlag(FileAttributes.ReparsePoint)).Sum(Sum);

    Slot Held(CopyLease copy)
    {
        lock (sync)
        {
            if (slots.Values.FirstOrDefault(s => s.Lease == copy.Id) is { } slot) return slot;
        }
        throw CopyWords.Refuse("that copy is not held by this lease", CopyWords.RefusedHeld);
    }

    void Refuse(Slot slot, CopyRefusedException e)
    {
        lock (sync) slot.Refused = e.Reason;
    }

    /// <summary>Saves what is unsaved (logged), cleans the slot and unlocks it: a slot a holder leaves is ready for the next.</summary>
    void Settle(Slot slot)
    {
        Save(slot.N);
        SlotGit.Clean(PathOf(slot.N));
        SlotGit.Unlock(main, NameOf(slot.N));
    }

    string? Save(int n)
    {
        log.Append(new SlotFact("save", n, SlotFact.Intent));
        var id = SlotGit.Save(PathOf(n), clock.GetUtcNow());
        log.Append(new SlotFact("save", n, SlotFact.End, Save: id));
        return id;
    }

    /// <summary>Deletes a slot by the keeper's own walk (links unlinked, never followed), then forgets its worktree. Never git's remove. A whole slot is saved
    /// first, so a write that came after its holder left is never lost (one half made or half removed holds nothing of anyone's). A folder the system will not
    /// let go leaves the slot unusable, with why and never free, and false; the next start removes it again.</summary>
    bool Discard(int n, bool whole = false)
    {
        if (whole) Save(n);
        log.Append(new SlotFact("remove", n, SlotFact.Intent));
        try
        {
            SlotFiles.Remove(PathOf(n));
            SlotGit.Prune(main, NameOf(n), PathOf(n));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lock (sync) slots[n] = new Slot(n, clock.GetUtcNow()) { Lease = Unusable, Refused = CopyWords.Say(CopyWords.Unusable) };
            return false;
        }
        log.Append(new SlotFact("remove", n, SlotFact.End));
        lock (sync) slots.Remove(n);
        return true;
    }

    void WakeAll()
    {
        lock (sync) foreach (var w in queue) w.Signal.TrySetResult();
    }

    /// <summary>One keeper per repository across processes: an exclusive lock file under the copies root, held open until disposed.
    /// Another holder refuses the start, naming its process.</summary>
    void Keep()
    {
        if (keeping is not null) return;
        Directory.CreateDirectory(options.Root);
        var path = Path.Combine(options.Root, repo.Value + ".keeper");
        try { keeping = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read); }
        catch (IOException)
        {
            string holder;
            try
            {
                using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                holder = reader.ReadToEnd().Trim();
            }
            catch (IOException) { holder = "?"; }
            throw CopyWords.Refuse($"another process ({holder}) is keeping the copies of {repo.Value}", CopyWords.RefusedKeeper, ("holder", holder));
        }
        keeping.SetLength(0);
        keeping.Write(System.Text.Encoding.ASCII.GetBytes(Environment.ProcessId.ToString()));
        keeping.Flush();
    }

    public void Dispose() => keeping?.Dispose();

    /// <summary>The first use after a start: the log's fold, the slot folders and the registered worktrees agree again. A half-made or
    /// half-removed slot is removed; one whose holder is gone, and a folder nothing logged, is saved then freed or removed; a slot
    /// whose save is refused stays, with the reason, for root.</summary>
    void Start()
    {
        Keep();
        if (started) return;
        var folded = SlotFold.Of(log.Read().Select(e => e.Fact));
        var onDisk = Directory.Exists(folder)
            ? Directory.GetDirectories(folder, "k-*").Select(d => Path.GetFileName(d)[2..]).Where(s => int.TryParse(s, out _)).Select(int.Parse)
            : [];
        foreach (var n in folded.Keys.Union(onDisk).Order().ToList())
        {
            var known = folded.TryGetValue(n, out var state);
            if (Directory.Exists(PathOf(n)) && (new DirectoryInfo(PathOf(n)).Attributes.HasFlag(FileAttributes.ReparsePoint) || (!known && !SlotGit.IsOurs(main, PathOf(n)))))
            {
                // Not ours to open or clean: a link, or a folder this repository did not make. Left as found, shown, its number skipped.
                lock (sync) slots[n] = new Slot(n, clock.GetUtcNow()) { Lease = Stranger, Refused = CopyWords.Say(CopyWords.Stranger) };
                continue;
            }
            if (!Directory.Exists(PathOf(n)) || (known && state is SlotState.Making or SlotState.Removing)) { Discard(n); continue; }
            if (known && state == SlotState.Free) { lock (sync) slots[n] = new Slot(n, clock.GetUtcNow()); continue; }
            var held = new Slot(n, clock.GetUtcNow()) { Lease = "restart" };
            try
            {
                Settle(held);
                if (known) { log.Append(new SlotFact("free", n, SlotFact.End)); held.Lease = null; lock (sync) slots[n] = held; }
                else Discard(n);
            }
            catch (CopyRefusedException e)
            {
                held.Refused = e.Reason;
                lock (sync) slots[n] = held;
            }
        }
        foreach (var name in SlotGit.Registered(main).Where(r => r.StartsWith("k-") && int.TryParse(r[2..], out var n) && !Directory.Exists(PathOf(n))))
            SlotGit.Prune(main, name, PathOf(int.Parse(name[2..])));
        started = true;
    }
}
