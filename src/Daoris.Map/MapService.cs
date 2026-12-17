using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Map.RepositoryMap;

namespace Daoris.Map;

/// <summary>The reader orders configuration, corrections and replies. One worker reads
/// files while new requests and branch moves collect into the next batch.</summary>
public sealed partial class MapService
{
    readonly RecordWrites writes;
    readonly RepositoryMap state = new();
    readonly CancellationTokenSource closing = new();
    readonly Channel<string> moves = Channel.CreateUnbounded<string>();
    readonly List<Task> watchers = [];
    CancellationTokenSource watching = new();
    Task subscribed = Task.CompletedTask;
    readonly HashSet<string> pending = [];
    readonly List<(string Name, Read Request)> waiting = [];
    Handle Handle => writes.Handle;
    readonly GitReader git;
    MapService(RecordWrites writes, string? path) => (this.writes, git) = (writes, new(writes, path));

    public static IReadOnlyDictionary<string, Door> Doors => field ??= Declarations();
    static IReadOnlyDictionary<string, Door> Declarations()
    {
        using var reader = new StreamReader(typeof(MapService).Assembly.GetManifestResourceStream("Daoris.Map.Doors.json")!);
        return SettingsFile.Read(new(Member), reader.ReadToEnd(), Scope.Machine).Doors;
    }

    public static async Task<MapService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until, string? path = null)
    {
        var service = new MapService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), path);
        const string facts = "map.facts";
        var through = await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(facts,
            [.. Watched, RuntimeProtocol.Closed], fromStart: true, until), until);
        while (await handle.ReadThroughAsync(facts, through).WaitAsync(until) is { } row)
            service.state.Apply(row.Message.Message);
        await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return service;
    }

    internal static string Git(Repository repo) => repo.Folder.TrimEnd('/') + "/.git";

    void Register()
    {
        watching.Cancel();
        watching.Dispose();
        watching = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        watchers.RemoveAll(t => t.IsCompletedSuccessfully);
        pending.Clear();
        var subscriptions = new List<Task>();
        foreach (var repo in state.Registered)
        {
            pending.Add(repo.Name);
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            subscriptions.Add(ready.Task);
            watchers.Add(WatchAsync(repo, ready, watching.Token));
        }
        subscribed = Task.WhenAll(subscriptions);
    }

    // The initial batch follows the first subscription attempts, even on failure.
    // After a lost watch, recheck on both loss and recovery to cover the gap.
    async Task WatchAsync(Repository repo, TaskCompletionSource ready, CancellationToken ct)
    {
        var hal = new HalClient(Handle);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var opened = await hal.WatchAsync(Git(repo), 64, writes.Deadline, cancel: ct);
                var first = ready.TrySetResult();
                if (opened.Value is { } watch)
                {
                    using (watch)
                    {
                        if (!first) moves.Writer.TryWrite(repo.Name);
                        await foreach (var change in watch.WithCancellation(ct))
                            if (change.Rescan || change.Path == "packed-refs" || change.Path == "refs/heads/" + repo.Line)
                                moves.Writer.TryWrite(repo.Name);
                        if (!ct.IsCancellationRequested) moves.Writer.TryWrite(repo.Name);
                    }
                }
                await Task.Delay(TimeSpan.FromSeconds(5), writes.Clock, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
        finally { ready.TrySetResult(); }
    }

    // A background trigger owns its scan. A requested batch lasts only while
    // somebody still wants it. Replacing registrations cancels either kind.
    async Task<Snapshot[]> BatchAsync(HashSet<string> names, (string Name, Read Request)[] calls)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(watching.Token);
        var remaining = calls.Length;
        var releases = names.Count == 0 ? calls.Select(call => call.Request.Ended.Register(() =>
        {
            if (Interlocked.Decrement(ref remaining) == 0) stop.Cancel();
        })).ToArray() : [];
        try
        {
            foreach (var (name, call) in calls)
                if (!call.Ended.IsCancellationRequested) names.Add(name);
            var scan = new Refresh(writes, git, state.Registered, new(state.Kept), stop.Token);
            await subscribed.WaitAsync(stop.Token);
            return await Task.Run(() => scan.ReadAsync(names), stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return []; }
        finally { foreach (var release in releases) release.Dispose(); }
    }

    public async Task RunAsync()
    {
        Task<Snapshot[]>? batch = null;
        (string Name, Read Request)[] answering = [];
        Repository[]? registrations = null;
        try
        {
            Register();
            var moved = moves.Reader.WaitToReadAsync(closing.Token).AsTask();
            Task RenewAt() => Task.Delay(writes.Lease / 2, writes.Clock, closing.Token);
            var renew = RenewAt();
            Task<Read?>? next = null;
            while (true)
            {
                if (batch is null && (pending.Count > 0 || waiting.Count > 0))
                {
                    answering = [.. waiting];
                    waiting.Clear();
                    var names = new HashSet<string>(pending);
                    pending.Clear();
                    registrations = state.Registered;
                    batch = BatchAsync(names, answering);
                }
                next ??= Handle.ReadAsync();
                var done = batch is null ? await Task.WhenAny(renew, next, moved) : await Task.WhenAny(renew, batch, next, moved);
                if (done == renew)
                {
                    foreach (var (_, request) in answering.Concat(waiting))
                        if (!request.Ended.IsCancellationRequested) await writes.RetryAsync(() => Handle.Renew(request.Receipt));
                    renew = RenewAt();
                    continue;
                }
                if (done == batch)
                {
                    var results = await batch!;
                    batch = null;
                    if (registrations != state.Registered) { waiting.AddRange(answering); answering = []; continue; }
                    if (results.Length > 0)
                    {
                        var fact = new Message(Scanned, Member.Name) { Body = JsonSerializer.Serialize(results, Wire) };
                        await writes.RetryAsync(() => Handle.SendAdmittedAsync(fact), closing.Token);
                        state.Apply(fact);
                    }
                    foreach (var (name, request) in answering)
                    {
                        var coverage = state.Report(name)?.Coverage;
                        await ReplyAsync(request, coverage, coverage is null ? "Repository removed." : coverage.Failure);
                    }
                    answering = [];
                    continue;
                }
                if (done == moved)
                {
                    while (moves.Reader.TryRead(out var name)) pending.Add(name);
                    moved = moves.Reader.WaitToReadAsync(closing.Token).AsTask();
                    continue;
                }
                if (await next is not { } read) break;
                next = null;
                using var attachment = read.Attachment;
                var message = read.Message.Message;
                if (read.Receipt == 0)
                {
                    if (message.Kind == RuntimeProtocol.Closed) pending.UnionWith(state.Registered.Select(r => r.Name));
                    else if (message.Kind is ConfigurationService.Loaded or ConfigurationService.Changed && state.Apply(message)) Register();
                }
                else if (!read.Request)
                {
                    if (message.Kind == HalProtocol.ProcEnded) git.Exited(message);
                    await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt));
                }
                else await ServeAsync(read);
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            closing.Cancel();
            git.Dispose();
            if (batch is not null) watchers.Add(batch);
            try { await Task.WhenAll(watchers); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            watching.Dispose();
            closing.Dispose();
        }
    }

    async Task ServeAsync(Read read)
    {
        var request = read.Message.Message;
        try
        {
            if (read.Group != Member.Name || !Member.Served.Contains(request.Kind)) throw new JsonException("Broadcast a Map request.");
            var input = JsonElement.Parse(request.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            Doors[request.Kind[4..^2]].ValidateInput(input);
            string Field(string key) => input.GetProperty(key).GetString() is { } text && !string.IsNullOrWhiteSpace(text)
                ? text : throw new JsonException($"Give a nonblank {key}.");
            var name = Field("repository");
            Place.RequireRepository(read.Sender!, name);
            if (read.Sender is { Parent: not null } sender &&
                state.Registered.FirstOrDefault(r => r.Name == name)?.Workspace is { } workspace &&
                (sender.Attrs["place"] is not Value.Texts places || !places.V.Contains(Scope.Workspace(workspace).Name)))
                throw new JsonException("Use your own workspace.");
            var report = state.Report(name, input.TryGetProperty("brief", out _) ? Field("brief") : null)
                ?? throw new JsonException("Name a registered repository.");
            if (request.Kind == Query) { await ReplyAsync(read, report); return; }
            if (request.Kind == Refresh) { waiting.Add((name, read)); return; }
            var edge = new EdgeKey(name, Field("provider"), new(Field("kind"), Field("key")));
            if (edge.Surface.Problem() is { } problem) throw new JsonException(problem);
            var act = Enum.Parse<CorrectionAct>(Field("action"), true);
            if (!report.Others.Contains(edge.Provider)) throw new JsonException("Name another repository in this workspace.");
            var prior = report.Uses.FirstOrDefault(e => e.Key == edge);
            if (act != CorrectionAct.Restore && !report.Kinds.Contains(edge.Surface.Kind, StringComparer.OrdinalIgnoreCase))
                throw new JsonException("Use a workspace surface kind.");
            if (prior is null ? act != CorrectionAct.Add : !prior.Actions().Contains(Field("action")))
                throw new JsonException("This correction is not available.");
            var correction = new Correction(act, edge, Field("reason"), RuntimeService.From(read.Sender!));
            var body = JsonSerializer.Serialize(correction, Wire);
            var fact = new Message(Corrected, name) { Body = body, Re = read.Message.Seq };
            var committed = await writes.RetryAsync(() =>
            {
                using var unit = Handle.BeginUnit();
                unit.Send(fact);
                unit.Acknowledge(read.Receipt, new(RuntimeProtocol.Done, request.Subject) { Text = body });
                return unit.CommitAsync();
            });
            if (committed[0].Verdict == Verdict.Admitted) state.Apply(fact);
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            await ReplyAsync(read, null, e.Message);
        }
    }

    Task ReplyAsync(Read read, object? value, string? failure = null) => writes.RetryAsync(() =>
        Handle.Acknowledge(read.Receipt, read.Ended.IsCancellationRequested ? null :
            new(failure is null ? RuntimeProtocol.Done : RuntimeProtocol.Refused, read.Message.Message.Subject)
            { Text = failure ?? JsonSerializer.Serialize(value, Wire) }));
}
