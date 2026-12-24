using System.Collections.Concurrent;
using Daoris.Admission;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>What the host adds to the variables of a program that is about to start in a session's folder, the agent's own and the terminal's alike.
/// The folder is named as Daoris names it, and <paramref name="system"/> is the system it starts on, a site's where it starts at one.</summary>
public delegate Task<IReadOnlyDictionary<string, string>> FolderVariables(HalClient hal, ProgramEnvironment system, string folder,
    IReadOnlyDictionary<string, string> variables, DateTimeOffset by, CancellationToken ct);

/// <summary>Each start has its own group. Its exit can arrive before the start reply or after
/// the session has changed machines. The route holds only that start's promise.</summary>
sealed class RunExits
{
    readonly ConcurrentDictionary<(long, string), Exit> pending = new();

    public sealed class Exit(Action remove) : TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        int readers;
        bool retired;

        public void Retire()
        {
            lock (this)
            {
                retired = true;
                if (readers != 0) return;
                remove();
                TrySetCanceled();
            }
        }

        public async Task<int> Read(CancellationToken ct)
        {
            lock (this) readers++;
            try { return await Task.WaitAsync(ct).ConfigureAwait(false); }
            finally { lock (this) if (--readers == 0 && retired) Retire(); }
        }
    }

    public Exit Expect(long owner, string launch) =>
        pending[(owner, launch)] = new(() => pending.TryRemove((owner, launch), out _));

    public void Forget(long owner, string launch) => pending.GetValueOrDefault((owner, launch))?.Retire();

    public void Ended(long owner, string tree, int code)
    {
        var slash = tree.LastIndexOf('/');
        if (slash > 0 && pending.TryRemove((owner, tree[..slash]), out var exit)) exit.TrySetResult(code);
    }
}

sealed class RunMachine(Handle agent, RunExits routes, CancellationToken detached, RecordWrites writes,
    Action<object> send, Func<string, TimeSpan, Task<GroupUsage?>> end, IEqualityComparer<string> names, Func<string, string> folderName, Ticket? place = null,
    Func<CancellationToken, Task<CallResult<ProgramEnvironment>>>? site = null, FolderVariables? forFolder = null) : IMachine
{
    readonly HalClient hal = new(agent);
    readonly ConcurrentDictionary<string, RunExits.Exit> exits = new();
    readonly CancellationTokenSource retired = new();
    readonly List<string> launches = [];
    readonly Dictionary<string, Task<GroupUsage?>> ending = [];
    long? opened;
    /// <summary>What the settled run cost the machine, where all of it was measured.</summary>
    public Cost? Took { get; private set; }

    /// <summary>The longest its programs are given to end by themselves. Every bound on the run's end adds it.</summary>
    public TimeSpan Grace { get; private set; }

    // Only the life registers or settles launches. A cancelled waiter cannot
    // take its name back, even if it withdraws before Hal answers the start.
    public sealed class Registration(RunMachine scope) : TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        public bool Active(RunMachine current) => scope == current && !scope.retired.IsCancellationRequested;
    }

    public async Task RegisterAsync(Registration request, Session session, int run, Func<SessionFact.RunOpening, Task> commit)
    {
        if (!request.Active(this)) return;
        var name = $"launch-{Guid.NewGuid():N}";
        try { await commit(new(session.Id, run, session.Attempt, name)).ConfigureAwait(false); }
        catch (Exception error) { request.SetException(error); return; }
        launches.Add(name);
        request.SetResult(name);
    }

    // Seal and adding the live name must agree on which went first, even on abandonment.
    public void Seal() { lock (launches) retired.Cancel(); }
    public bool Sealed => retired.IsCancellationRequested;

    public async Task SettleAsync()
    {
        Seal();
        try
        {
            var groups = await Task.WhenAll(launches.Select(EndLaunch)).ConfigureAwait(false);
            if (opened is { } first) Took = Cost.Of(groups, writes.Clock.GetElapsedTime(first));
        }
        finally { foreach (var name in launches) routes.Forget(agent.Consumer, name); }
    }

    // The driver's end of its program and the run's settlement share one end of the launch, and its reading. Only a failed one is tried again.
    Task<GroupUsage?> EndLaunch(string name)
    {
        lock (ending)
            return ending.GetValueOrDefault(name) is { IsFaulted: false, IsCanceled: false } shared ? shared : ending[name] = end(name, Grace);
    }

    // Set once the site is read, which is before the driver is given anything.
    SitePaths? there;
    string? asked;

    /// <summary>What the driver is given, as its programs name it. Everything else keeps Daoris's own spelling: the record, the session and Hal's file acts.</summary>
    public async Task<RunStart> ForSiteAsync(RunStart start, CancellationToken ct)
    {
        if (site is null) return start;
        var environment = (await EnvironmentAsync(ct).ConfigureAwait(false)).Required();
        var at = environment.Site!;
        return start with { Folder = environment.Folder(start.Folder), Env = start.Env.SetItems(start.Env.Select(v => KeyValuePair.Create(v.Key, at.Expand(v.Value)))) };
    }

    public Entry ForSite(Entry entry) => there is null || entry.Images is not { } images ? entry
        : entry with { Images = [.. images.Select(i => i with { Path = there.ToSite(i.Path) ?? i.Path })] };

    /// <summary>The end of a program that never answered. A start at a site always succeeds here, and what was to run the program there says by its
    /// code that it found none, or by its last words why it did not run.</summary>
    public Report.RunEnded Unanswered(Report.RunEnded end) => there is null || asked is null ? end : end.Exit switch
    {
        AccountPrograms.NoProgram => end with { Reason = $"{asked} is not installed at {there.Called}" },
        126 or -1 => end with { Reason = $"{asked} did not run at {there.Called}: {string.Join(' ', (end.LastLines ?? []).TakeLast(2))}" },
        _ => end,
    };

    /// <summary>A path as the driver or its program names it, in Daoris's spelling.</summary>
    public string FromSite(string path) => there?.ToHost(path) ?? path;

    public async Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct)
    {
        var stat = await writes.RetryAsync(() => hal.StatAsync(folderName(FromSite(path)), writes.Deadline, cancel: ct), ct).ConfigureAwait(false);
        return there is null || stat.Value is not { Resolved: { } real } entry ? stat : stat with { Value = entry with { Resolved = there.ToSite(real) } };
    }

    async Task<ILease> LeaseAsync(string folder, CancellationToken ct) =>
        (await writes.RetryAsync(() => hal.OpenLeaseAsync(folderName(FromSite(folder)), writes.Deadline, cancel: ct), ct).ConfigureAwait(false)).Required();

    public async Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct)
    {
        using var held = await LeaseAsync(folder, ct).ConfigureAwait(false);
        return await ReadFromAsync(held, suffix, names, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<(string Name, bool Folder)>> ListAsync(string folder, CancellationToken ct)
    {
        using var held = await LeaseAsync(folder, ct).ConfigureAwait(false);
        return await held.StatAsync("").ConfigureAwait(false) is not { Folder: true } ? []
            : [.. (await held.ListAsync().ConfigureAwait(false)).Select(item => (item.Path, item.Entry.Folder))];
    }

    public async Task<byte[]?> ReadFileAsync(string path, CancellationToken ct)
    {
        var slash = path.LastIndexOf('/');
        using var held = await LeaseAsync(path[..slash], ct).ConfigureAwait(false);
        return await held.StatAsync(path[(slash + 1)..]).ConfigureAwait(false) is { Folder: false }
            ? await held.ReadAsync(path[(slash + 1)..], ct).ConfigureAwait(false) : null;
    }

    internal static async Task<IReadOnlyList<byte[]>> ReadFromAsync(ILease held, string suffix, IEqualityComparer<string> names, CancellationToken ct)
    {
        // Keep the lease and the opening drain attached to an operation already in flight.
        ct.ThrowIfCancellationRequested();
        if (await held.StatAsync("").ConfigureAwait(false) is null) return [];
        ct.ThrowIfCancellationRequested();
        var files = new List<byte[]>();
        foreach (var (path, entry) in await held.ListAsync().ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            if (entry.Folder || path.Length < suffix.Length || !names.Equals(path[^suffix.Length..], suffix)) continue;
            files.Add(await held.ReadAsync(path, ct).ConfigureAwait(false) ?? throw new IOException("a listed file disappeared"));
        }
        ct.ThrowIfCancellationRequested();
        return files;
    }

    public async Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct)
    {
        if (site is null) return await writes.RetryAsync(() => hal.EnvironmentAsync(writes.Deadline, ct), ct).ConfigureAwait(false);
        var environment = await site(ct).ConfigureAwait(false);
        there = environment.Value?.Site ?? there;
        return environment;
    }

    public async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, ProgramGrace grace, CancellationToken ct)
    {
        if (retired.IsCancellationRequested) return new(Fault.GroupEnded, "the run is closing");
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct, retired.Token);
        var token = opening.Token;
        token.ThrowIfCancellationRequested();
        asked = program;
        var request = new Registration(this);
        send(request);
        var name = await request.Task.WaitAsync(writes.Lease, writes.Clock, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var group = await writes.RetryAsync(() => hal.OpenGroupAsync(name, writes.Deadline, cancel: token), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!group.Done) return new(group.Fault, group.Reason);
        lock (launches)
        {
            token.ThrowIfCancellationRequested();
            opened ??= writes.Clock.GetTimestamp();
            if (grace.Whole > Grace) Grace = grace.Whole;
            place?.Track(name);
        }
        var exit = routes.Expect(agent.Consumer, name);
        ProgramStarted? started = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (forFolder is not null)
            {
                // Last, so what the driver and the role set is there already.
                var system = (await EnvironmentAsync(token).ConfigureAwait(false)).Required();
                env = await writes.RetryAsync(() => forFolder(hal, system, folderName(FromSite(folder)), env, writes.Deadline, token), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
            }
            var start = await writes.RetryAsync(() => hal.StartAsync(program, args, folder, env, grace, writes.Deadline,
                group: name, tell: writes.Handle.Consumer, cancel: token, site: there?.Id), token).ConfigureAwait(false);
            started = start.Value;
            if (started is null) token.ThrowIfCancellationRequested();
            else exits[started.Tree] = exit;
            return started is null ? start : start with { Value = started with { Variables = env } };
        }
        finally
        {
            if (started is null) routes.Forget(agent.Consumer, name);
        }
    }

    public async Task<int> EndedAsync(string tree, CancellationToken ct)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct, detached);
        return await exits[tree].Read(waiting.Token).ConfigureAwait(false);
    }

    public Task EndAsync(string tree, CancellationToken ct) =>
        detached.IsCancellationRequested ? Task.FromCanceled(detached) : EndLaunch(tree[..tree.LastIndexOf('/')]).WaitAsync(ct);
}

public sealed partial class RuntimeService
{
    async Task<GroupUsage?> EndLaunchAsync(string name, CancellationToken until, DateTimeOffset? recovery = null, Ticket? place = null, TimeSpan grace = default)
    {
        var hal = new HalClient(handle);
        var deadline = recovery ?? writes.Deadline;
        async Task<CallResult<GroupUsage>> End()
        {
            until.ThrowIfCancellationRequested();
            using var bound = new CancellationTokenSource(policy.Ending + grace, clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(until, bound.Token);
            var token = linked.Token;
            try { return await hal.EndGroupAsync(name, deadline, token).WaitAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (bound.IsCancellationRequested) { return new(Fault.TimedOut); }
        }
        var result = await writes.RetryAsync(End, until, deadline,
            repeat: r => !r.Done && r.Fault is not (Fault.Refused or Fault.Denied or Fault.BadName)).ConfigureAwait(false);
        if (!result.Done) throw new FactRefused(result.Reason);
        place?.Finished(name);
        return result.Value;
    }
}
