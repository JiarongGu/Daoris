using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Repositories;
using Daoris.Runtime.Protocol;

namespace Daoris.Map;

/// <summary>Follows the main line of each registered repository, puts what the analysis reads there on the record and answers the doors. The reader orders
/// configuration, corrections and replies. One worker reads files while new requests and moves of the lines collect into the next batch.</summary>
public sealed partial class MapService
{
    readonly RecordWrites writes;
    readonly RepositoryMap state = new();
    readonly CancellationTokenSource closing = new();
    // Why nothing tells of a line for now.
    readonly Dictionary<(string Folder, string Line), string> failures = [];
    Task subscribed = Task.CompletedTask;
    readonly HashSet<string> pending = [];
    // The registered name each open session works under. A conversation outside every repository has none.
    readonly Dictionary<string, string> working = [];
    readonly List<(string Name, Read Request)> waiting = [];
    Handle Handle => writes.Handle;
    readonly CommitReader git;
    readonly ProjectAnalysis analysis;
    MapService(RecordWrites writes, ProgramEnvironment? handed) =>
        (this.writes, git, analysis) = (writes, new(writes, handed), new(new(Readers.Starters), writes.Clock));

    public static IReadOnlyDictionary<string, Door> Doors => field ??= SettingsFile.ReadDoors(typeof(MapService), new(Member));

    public static async Task<MapService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until, ProgramEnvironment? handed = null)
    {
        var service = new MapService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), handed);
        string[] kinds = [.. RepositoryMap.Watched.Append(RuntimeProtocol.Opened).Append(RuntimeProtocol.Closed).Order(StringComparer.Ordinal)];
        // A group keeps the kinds it was made with, so what it reads is part of its name, as with the window's.
        var facts = "map.facts/" + Hashes.Over(kinds);
        var through = await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(facts, kinds, fromStart: true, until), until);
        while (await handle.ReadThroughAsync(facts, through).WaitAsync(until) is { } row)
            if (!service.Follow(row.Message.Message)) service.state.Apply(row.Message.Message);
        await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return service;
    }

    // A close looks again only where its session worked. The branch watch finds what anyone else did.
    bool Follow(Message message)
    {
        if (message.Kind == RuntimeProtocol.Opened)
        {
            if (JsonElement.Parse(message.Body).GetProperty("place").Deserialize<Place>(MapProtocol.Json)!.Repository is { } repository)
                working[message.Subject] = repository;
        }
        else if (message.Kind != RuntimeProtocol.Closed) return false;
        else if (working.Remove(message.Subject, out var worked) && state.Registered.Any(r => r.Name == worked)) pending.Add(worked);
        return true;
    }

    // What one reading is for. A registration that changes one of its workspaces ends it, and what it was for is read anew.
    sealed class Batch(HashSet<string> names, (string Name, Read Request)[] calls, HashSet<string?> workspaces, CancellationToken closing)
    {
        public HashSet<string> Names => names;
        public (string Name, Read Request)[] Calls => calls;
        public CancellationTokenSource Stop { get; } = CancellationTokenSource.CreateLinkedTokenSource(closing);
        public Task<Snapshot[]> Results { get; set; } = null!;
        public bool Replaced { get; private set; }

        public void Replace(HashSet<string?> changed)
        {
            if (!workspaces.Overlaps(changed)) return;
            Replaced = true;
            Stop.Cancel();
        }
    }

    static (string Folder, string Line) LineOf(Repository repo) => (repo.Folder, repo.Line);

    // A workspace that gained, lost or changed a repository is looked at whole, for its kinds and candidates are others now. The rest keep
    // their watches, what is known of them and a reading under way.
    void Register(Repository[] before, Batch? batch)
    {
        var changed = before.Except(state.Registered).Concat(state.Registered.Except(before)).Select(r => r.Workspace).ToHashSet();
        pending.IntersectWith(state.Registered.Select(r => r.Name));
        pending.UnionWith(state.Registered.Where(r => changed.Contains(r.Workspace)).Select(r => r.Name));
        var lines = state.Registered.Select(LineOf).ToHashSet();
        foreach (var gone in failures.Keys.Where(line => !lines.Contains(line)).ToArray()) failures.Remove(gone);
        subscribed = git.Lines.Follow(lines);
        batch?.Replace(changed);
    }

    // Record what changed. A refresh somebody asked for also records when it looked.
    async Task PublishAsync(Snapshot[] results, params string[] asked)
    {
        bool News(Snapshot item)
        {
            if (state.Kept.GetValueOrDefault(item.Repository.Name) is not { } kept) return true;
            if (!asked.Contains(item.Repository.Name)) item = item with { Coverage = item.Coverage with { At = kept.Coverage.At } };
            return JsonSerializer.Serialize(item, MapProtocol.Json) != JsonSerializer.Serialize(kept, MapProtocol.Json);
        }
        results = [.. results.Select(item => failures.TryGetValue(LineOf(item.Repository), out var reason)
            ? item with { Coverage = item.Coverage with { Failure = reason } } : item).Where(News)];
        if (results.Length == 0) return;
        var fact = new Message(MapProtocol.Scanned, Member.Name) { Body = JsonSerializer.Serialize(results, MapProtocol.Json) };
        await writes.RetryAsync(() => Handle.SendAdmittedAsync(fact), closing.Token);
        state.Apply(fact);
    }

    async Task MovedAsync(LineMove move)
    {
        var line = (move.Folder, move.Branch);
        var repos = state.Registered.Where(r => LineOf(r) == line).Select(r => r.Name).ToArray();
        if (move.Lost is null)
        {
            failures.Remove(line);
            pending.UnionWith(repos);
        }
        else if ($"Branch watch unavailable: {move.Lost}" is var failure && failures.GetValueOrDefault(line) != failure)
        {
            failures[line] = failure;
            // Invalidate the last read immediately, even during another repository's scan.
            await PublishAsync([.. repos.Select(name => state.Kept.GetValueOrDefault(name)).OfType<Snapshot>()]);
        }
    }

    // A background trigger owns its scan. A requested batch lasts only while
    // somebody still wants it.
    Batch Begin()
    {
        var calls = waiting.ToArray();
        waiting.Clear();
        var background = pending.Count > 0;
        var names = new HashSet<string>(pending);
        pending.Clear();
        names.UnionWith(calls.Where(call => !call.Request.Ended.IsCancellationRequested).Select(call => call.Name));
        var batch = new Batch(names, calls, [.. state.Registered.Where(r => names.Contains(r.Name)).Select(r => r.Workspace)], closing.Token);
        batch.Results = ReadAsync(batch, background);
        return batch;
    }

    async Task<Snapshot[]> ReadAsync(Batch batch, bool background)
    {
        var stop = batch.Stop;
        var remaining = batch.Calls.Length;
        var releases = background ? [] : batch.Calls.Select(call => call.Request.Ended.Register(() =>
        {
            if (Interlocked.Decrement(ref remaining) == 0) stop.Cancel();
        })).ToArray();
        try
        {
            // The reader goes on folding meanwhile, so the worker has what stood at the start.
            var workspaces = state.Registered.GroupBy(r => r.Workspace).Where(w => w.Any(r => batch.Names.Contains(r.Name))).Select(w => w.ToDictionary(r => r.Name)).ToArray();
            var kept = state.Kept.ToDictionary(k => k.Key, ProjectRead (k) => k.Value);
            await subscribed.WaitAsync(stop.Token);
            return await Task.Run(async () =>
            {
                var results = new List<Snapshot>();
                foreach (var workspace in workspaces)
                    results.AddRange((await analysis.ReadAsync(workspace.ToDictionary(r => r.Key, IProjectFiles (r) => new CommitFiles(writes, git, r.Value)),
                        kept, batch.Names, stop.Token)).Select(read => Snapshot.Of(workspace[read.Coverage.Repo], read)));
                return results.ToArray();
            }, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return []; }
        finally
        {
            git.Release();
            foreach (var release in releases) release.Dispose();
        }
    }

    public async Task RunAsync()
    {
        Batch? batch = null;
        try
        {
            Register([], null);
            var moved = git.Lines.WaitAsync(closing.Token).AsTask();
            Task RenewAt() => Task.Delay(writes.Lease / 2, writes.Clock, closing.Token);
            var renew = RenewAt();
            Task<Read?>? next = null;
            while (true)
            {
                if (batch is null && (pending.Count > 0 || waiting.Count > 0)) batch = Begin();
                next ??= Handle.ReadAsync();
                var done = batch is null ? await Task.WhenAny(renew, next, moved) : await Task.WhenAny(renew, next, moved, batch.Results);
                if (done == renew)
                {
                    foreach (var (_, request) in (batch?.Calls ?? []).Concat(waiting))
                        if (!request.Ended.IsCancellationRequested) await writes.RetryAsync(() => Handle.Renew(request.Receipt));
                    renew = RenewAt();
                    continue;
                }
                if (batch is not null && done == batch.Results)
                {
                    var (finished, results) = (batch, await batch.Results);
                    batch = null;
                    if (finished.Replaced) pending.UnionWith(finished.Names.Where(name => state.Registered.Any(r => r.Name == name)));
                    else await PublishAsync(results, [.. finished.Calls.Select(call => call.Name)]);
                    foreach (var (name, request) in finished.Calls)
                    {
                        if (Refusal(request, name) is { } reason) await ReplyAsync(request, null, reason);
                        else if (finished.Replaced) waiting.Add((name, request));
                        else
                        {
                            var coverage = state.Kept.GetValueOrDefault(name)?.Coverage ?? ProjectRead.None(name).Coverage;
                            await ReplyAsync(request, coverage, coverage.Failure);
                        }
                    }
                    finished.Stop.Dispose();
                    continue;
                }
                if (done == moved)
                {
                    while (git.Lines.TryTake(out var move)) await MovedAsync(move);
                    moved = git.Lines.WaitAsync(closing.Token).AsTask();
                    continue;
                }
                if (await next is not { } read) break;
                next = null;
                using var attachment = read.Attachment;
                var message = read.Message.Message;
                if (read.Receipt == 0)
                {
                    var before = state.Registered;
                    if (!Follow(message) && message.Kind is ConfigurationService.Loaded or ConfigurationService.Changed && state.Apply(message))
                        Register(before, batch);
                }
                else if (!read.Request)
                {
                    if (message.Kind == HalProtocol.ProcEnded) git.Told(message);
                    await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt));
                }
                else await ServeAsync(read);
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            closing.Cancel();
            await git.DisposeAsync();
            if (batch is not null)
                try { await batch.Results; }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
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
            Places.RequireRepository(read.Sender!, name);
            if (Refusal(read, name) is { } reason) throw new JsonException(reason);
            if (request.Kind == MapProtocol.Query)
            {
                int Page(string key) => !input.TryGetProperty(key, out var value) ? 0 :
                    value.TryGetInt32(out var page) ? page : throw new JsonException($"Give an integer {key}.");
                await ReplyAsync(read, state.Report(name, input.TryGetProperty("brief", out _) ? Field("brief") : null,
                    Page("page"), Page("locationPage")));
                return;
            }
            if (request.Kind == MapProtocol.Refresh) { waiting.Add((name, read)); return; }
            var edge = new EdgeKey(name, Field("provider"), new(Field("kind"), Field("key")));
            var act = Enum.Parse<CorrectionAct>(Field("action"), true);
            if (state.Full(name)!.Refusal(edge, act) is { } refusal) throw new JsonException(refusal);
            var correction = new Correction(act, edge, Field("reason"), Services.From(read.Sender!), Services.Seat(read));
            var body = JsonSerializer.Serialize(correction, MapProtocol.Json);
            var fact = new Message(MapProtocol.Corrected, name) { Body = body, Re = read.Message.Seq };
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
            { Text = failure ?? JsonSerializer.Serialize(value, MapProtocol.Json) }));
}
