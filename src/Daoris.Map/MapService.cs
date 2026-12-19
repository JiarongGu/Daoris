using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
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
    sealed record Move(Repository Repo, CancellationToken Registration, string? Failure = null);
    readonly Channel<Move> moves = Channel.CreateUnbounded<Move>();
    readonly Dictionary<string, string> failures = [];
    readonly List<Task> watchers = [];
    CancellationTokenSource watching = new();
    Task subscribed = Task.CompletedTask;
    readonly HashSet<string> pending = [];
    readonly List<(string Name, Read Request)> waiting = [];
    Handle Handle => writes.Handle;
    readonly GitReader git;
    MapService(RecordWrites writes, ProgramEnvironment? handed) => (this.writes, git) = (writes, new(writes, handed));

    public static IReadOnlyDictionary<string, Door> Doors => field ??= Declarations();
    static IReadOnlyDictionary<string, Door> Declarations()
    {
        using var reader = new StreamReader(typeof(MapService).Assembly.GetManifestResourceStream("Daoris.Map.Doors.json")!);
        return SettingsFile.Read(new(Member), reader.ReadToEnd(), Scope.Machine).Doors;
    }

    public static async Task<MapService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until, ProgramEnvironment? handed = null)
    {
        var service = new MapService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), handed);
        const string facts = "map.facts";
        var through = await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(facts,
            [.. Watched, RuntimeProtocol.Closed], fromStart: true, until), until);
        while (await handle.ReadThroughAsync(facts, through).WaitAsync(until) is { } row)
            service.state.Apply(row.Message.Message);
        await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return service;
    }

    void Register()
    {
        watching.Cancel();
        watching.Dispose();
        watching = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        watchers.RemoveAll(t => t.IsCompletedSuccessfully);
        pending.Clear();
        failures.Clear();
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
        var seconds = 5;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string reason;
                try
                {
                    var path = repo.Folder.TrimEnd('/') + "/.git";
                    using var watch = (await hal.WatchAsync(path, 64, writes.Deadline, cancel: ct)).OrThrow()!;
                    if (!ready.TrySetResult()) moves.Writer.TryWrite(new(repo, ct));
                    seconds = 5;
                    await foreach (var change in watch.WithCancellation(ct))
                        if (change.Rescan || change.Path == "packed-refs" || change.Path == "refs/heads/" + repo.Line)
                            moves.Writer.TryWrite(new(repo, ct));
                    reason = "the subscription ended";
                }
                catch (Exception e) when (e is HalFault or TimeoutException || Handle.IsTransient(e)) { reason = e.Message; }
                ct.ThrowIfCancellationRequested();
                moves.Writer.TryWrite(new(repo, ct, $"Branch watch unavailable: {reason}"));
                ready.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(seconds), writes.Clock, ct);
                seconds = Math.Min(seconds * 2, 60);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
        finally { ready.TrySetResult(); }
    }

    async Task PublishAsync(Snapshot[] results)
    {
        for (int i = 0; i < results.Length; i++)
        {
            var item = results[i];
            if (failures.TryGetValue(item.Repository.Name, out var reason))
                results[i] = item with { Coverage = item.Coverage with { Failure = reason } };
        }
        var fact = new Message(Scanned, Member.Name) { Body = JsonSerializer.Serialize(results, Wire) };
        await writes.RetryAsync(() => Handle.SendAdmittedAsync(fact), closing.Token);
        state.Apply(fact);
    }

    async Task MovedAsync(Move move)
    {
        if (move.Registration.IsCancellationRequested) return;
        var name = move.Repo.Name;
        if (move.Failure is null)
        {
            failures.Remove(name);
            pending.Add(name);
        }
        else if (failures.GetValueOrDefault(name) != move.Failure)
        {
            failures[name] = move.Failure;
            // Invalidate the last read immediately, even during another repository's scan.
            if (state.Kept.TryGetValue(name, out var prior)) await PublishAsync([prior]);
        }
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
                var done = batch is null ? await Task.WhenAny(renew, next, moved) : await Task.WhenAny(renew, next, moved, batch);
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
                    var replaced = registrations != state.Registered;
                    if (!replaced && results.Length > 0) await PublishAsync(results);
                    foreach (var (name, request) in answering)
                    {
                        if (Refusal(request, name) is { } reason) await ReplyAsync(request, null, reason);
                        else if (replaced) waiting.Add((name, request));
                        else
                        {
                            var coverage = state.Kept.GetValueOrDefault(name)?.Coverage ?? Empty(name);
                            await ReplyAsync(request, coverage, coverage.Failure);
                        }
                    }
                    answering = [];
                    continue;
                }
                if (done == moved)
                {
                    while (moves.Reader.TryRead(out var move)) await MovedAsync(move);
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

    string? Refusal(Read read, string name)
    {
        if (!state.Registered.Any(r => r.Name == name)) return "Name a registered repository.";
        return read.Sender is { Parent: not null } sender &&
            (sender.Attrs["place"] is not Value.Texts places || !state.InWorkspace(name, places.V))
            ? "Use your own workspace." : null;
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
            if (Refusal(read, name) is { } reason) throw new JsonException(reason);
            if (request.Kind == Query)
            {
                int Page(string key) => !input.TryGetProperty(key, out var value) ? 0 :
                    value.TryGetInt32(out var page) ? page : throw new JsonException($"Give an integer {key}.");
                await ReplyAsync(read, state.Report(name, input.TryGetProperty("brief", out _) ? Field("brief") : null,
                    Page("page"), Page("locationPage")));
                return;
            }
            if (request.Kind == Refresh) { waiting.Add((name, read)); return; }
            var report = state.Full(name)!;
            var edge = new EdgeKey(name, Field("provider"), new(Field("kind"), Field("key")));
            if (edge.Surface.Problem() is { } problem) throw new JsonException(problem);
            var act = Enum.Parse<CorrectionAct>(Field("action"), true);
            if (!report.Others.Contains(edge.Provider)) throw new JsonException("Name another repository in this workspace.");
            var prior = report.Uses.FirstOrDefault(e => e.Key == edge);
            if (act != CorrectionAct.Restore && !report.Kinds.Contains(edge.Surface.Kind, StringComparer.OrdinalIgnoreCase))
                throw new JsonException("Use a workspace surface kind.");
            if (prior is null ? act != CorrectionAct.Add : !prior.Actions().Contains(Field("action")))
                throw new JsonException("This correction is not available.");
            var correction = new Correction(act, edge, Field("reason"), Services.From(read.Sender!), Services.Seat(read));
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
