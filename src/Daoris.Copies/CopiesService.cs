using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>One taking group serializes reservations against the machine's disk budget.
/// Only the committed hand-off leaves a copy in the caller's care.</summary>
public sealed partial class CopiesService
{
    sealed record Request(string Repository, string Task, string Branch, string? Commit, string? Line, bool Detached);
    sealed record Release(string Id);
    sealed record Compare(string Head);
    sealed record Occupant(CopyLease Copy, string? Identity = null, CopyReturn? Return = null, TimeSpan? Creation = null,
        long? Holder = null, bool TaskOwned = false, LandResult? Prepared = null, string? Proven = null,
        string[]? Brought = null);

    readonly Dictionary<string, (string Kind, Occupant State)> occupants = [];
    readonly RecordWrites writes;
    readonly Programs programs;
    readonly CopyFiles browser;
    readonly Worktrees trees;
    readonly Projects projects;
    readonly string root;
    readonly long budget;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;

    CopiesService(RecordWrites writes, string home, long budget, ProgramEnvironment? handed)
    {
        this.writes = writes;
        this.budget = budget;
        root = $"{home.TrimEnd('/')}/copies";
        programs = new(writes, handed);
        browser = new(programs);
        trees = new(programs, writes);
        projects = new(programs, writes, $"{home.TrimEnd('/')}/projects");
    }

    public static async Task<CopiesService> OpenAsync(Handle handle, string home, long budget, TimeSpan lease, TimeProvider clock,
        CancellationToken until, ProgramEnvironment? handed = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var service = new CopiesService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), home, budget, handed);
        const string watch = "copies.facts";
        var boot = handle.AtOpen(new(Member.Name)).Through;
        var through = await handle.DeclareAndJoinAsync(watch, Member.Publications, fromStart: true, until);
        while (await handle.ReadThroughAsync(watch, through).WaitAsync(until) is { } read)
        {
            var message = read.Message.Message;
            var state = JsonSerializer.Deserialize<Occupant>(message.Body, Wire)!;
            // A new kernel ends consumer leases. Work returns a task copy explicitly.
            if (message.Kind == Held && read.Message.Seq <= boot) state = state with { Holder = null };
            service.Fold(message.Kind, state);
        }
        await handle.SendAdmittedAsync(new(Kinds.GroupLeave, watch)
        {
            Body = JsonSerializer.Serialize(new { group = watch, consumer = handle.Consumer }),
        });
        // No other request can arrive during recovery. A failed external act stays owed.
        foreach (var (kind, state) in service.occupants.Values.ToArray())
        {
            if (kind == Removed || kind == Held && (state.TaskOwned || state.Holder is not null)) continue;
            until.ThrowIfCancellationRequested();
            await service.CleanupAsync(state.Copy.Id);
        }
        await handle.DeclareAndJoinAsync(Member.Name, [.. Member.Served, Kinds.ConsumerEnded], 1, lease, until: until);
        return service;
    }

    public async Task RunAsync()
    {
        try
        {
            while (await programs.NextAsync() is { } read)
            {
                if (!read.Request || read.Group is null)
                {
                    if (read.Message is { From: null, Message.Kind: Kinds.ConsumerEnded } ended &&
                        ended.Message.Attrs["consumer"] is Value.Number holder)
                        foreach (var (_, state) in occupants.Values.Where(o => o.State.Holder == (long)holder.V).ToArray())
                            await CleanupAsync(state.Copy.Id);
                    await programs.Notice(read);
                    continue;
                }
                using var attachment = read.Attachment;
                using var bound = new CancellationTokenSource(writes.Lease * 0.9, writes.Clock);
                using var working = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, bound.Token);
                var message = read.Message.Message;
                Message reply;
                Attachment<CopyPage>? live = null;
                string? cleanup = null;
                try
                {
                    var ct = working.Token;
                    if (message.Kind is Take or Proof)
                    {
                        await CreateAsync(read, ct);
                        continue;
                    }
                    if (message.Kind == Candidate && JsonSerializer.Deserialize<Request>(message.Body, Wire)
                        is { Repository.Length: > 0, Branch.Length: > 0, Line.Length: > 0 } source)
                    {
                        var repo = source.Repository;
                        var commit = await trees.ResolveAsync(repo, source.Branch, null, ct);
                        var head = await trees.ResolveAsync(repo, source.Line, null, ct);
                        var tree = await programs.Git(repo, ct, "rev-parse", "--verify", $"{commit}^{{tree}}");
                        reply = Answer(message.Subject, new CandidateSource(commit, tree, head,
                            await CheckoutFiles.DeclarationAsync(programs, repo, head, ct)));
                    }
                    else if (message.Kind == Browse && JsonSerializer.Deserialize<BrowseRequest>(message.Body, Wire) is { } browse)
                    {
                        var page = await BrowseAsync(browse, ct);
                        reply = Answer(message.Subject, new { page.Stamp, page.Issue, page.Base, page.Candidate, page.Head });
                        live = new(page);
                    }
                    else if (message.Kind == Blob && attachment is Attachment<byte[]> bytes)
                        reply = Answer(message.Subject, await programs.BlobAsync(message.Subject, ct, input: bytes.Value));
                    else if (message.Kind is Prepare or Landed)
                        reply = Answer(message.Subject, await LandAsync(read, ct));
                    // This single reader can answer only after the withdrawn preparation has unwound.
                    else if (message.Kind == Settled)
                        reply = Answer(message.Subject, new { });
                    else if (message.Kind == Inspect && JsonSerializer.Deserialize<Compare>(message.Body, Wire) is { Head.Length: > 0 } compare)
                        reply = Answer(message.Subject, await InspectAsync(message.Subject, compare.Head, read.Message.From, ct));
                    else if (message.Kind == Return && JsonSerializer.Deserialize<Release>(message.Body, Wire) is { Id.Length: > 0 } give)
                    {
                        var report = await ReleaseAsync(give.Id);
                        reply = Answer(message.Subject, report);
                        if (report.Pending is not null) cleanup = give.Id;
                    }
                    else if (message.Kind == Init)
                        reply = new(Done, message.Subject) { Text = await projects.InitAsync(message.Text, message.Subject, message.Body, ct) };
                    else if (message.Kind == Usage)
                    {
                        var usage = await UsageAsync(ct);
                        reply = Answer(message.Subject, usage with
                        {
                            Returns = [.. occupants.Values.Select(o => o.State.Return)
                                .OfType<CopyReturn>().Where(r => r.Save is not null || r.Pending is not null)],
                        });
                    }
                    else throw new ArgumentException("Invalid Copies request");
                }
                catch (Exception error)
                {
                    reply = new(Refused, message.Subject) { Text = error.Message };
                }
                await writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt, reply, live));
                if (cleanup is not null) await CleanupAsync(cleanup);
            }
        }
        catch (ObjectDisposedException) { }
    }

    static Message Answer(string subject, object body) => new(Done, subject) { Body = JsonSerializer.Serialize(body, Wire) };

    async Task<Inspection> InspectAsync(string id, string head, long? owner, CancellationToken ct)
    {
        if (!occupants.TryGetValue(id, out var entry) || entry.Kind != Held || entry.State.Holder != owner ||
            entry.State.Copy is not { Branch: null } proof || head.Length != proof.Commit.Length || !head.All(char.IsAsciiHexDigit))
            return new(false, null, "Expected a held proof and a destination commit.");
        try
        {
            await trees.CheckAsync(proof, entry.State.Identity!, ct, reading: true);
            var patch = await programs.Git(proof.Path, ct, "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--full-index",
                $"{head}...{proof.Commit}", "--");
            var idLine = patch.Length == 0 ? "" : await programs.Feed(proof.Path, patch + "\n", ct, "patch-id", "--stable");
            return new(true, patch, null, idLine.Split(' ')[0]);
        }
        catch (IOException error) { return new(false, null, error.Message); }
    }

    void Fold(string kind, Occupant state) => occupants[state.Copy.Id] = (kind, state);

    // The publication and the successful take reply commit together, including across withdrawal.
    async Task RecordAsync(string kind, Occupant state, Read? handoff = null)
    {
        var fact = new Message(kind, state.Copy.Id) { Body = JsonSerializer.Serialize(state, Wire), Re = handoff?.Message.Seq };
        await writes.RetryAsync(async () =>
        {
            using var unit = writes.Handle.BeginUnit();
            unit.Send(fact);
            if (handoff is not null) unit.Acknowledge(handoff.Receipt, Answer(handoff.Message.Message.Subject, state.Copy));
            var result = await unit.CommitAsync();
            if (result.FirstOrDefault(r => r.Verdict != Verdict.Admitted) is { } failed)
                throw new InvalidOperationException(failed.Reason ?? "Copies could not commit the hand-off");
        });
        Fold(kind, state);
    }

    async Task<CopyUsage> UsageAsync(CancellationToken ct)
    {
        using var files = await programs.OpenAsync(root, ct);
        var bytes = await CheckoutFiles.BytesAsync(files, ct);
        return new(bytes, budget);
    }

    async Task CheckBudgetAsync(CancellationToken ct)
    {
        var usage = await UsageAsync(ct);
        if (usage.Bytes > budget) throw new CopyRefusedException($"Copies holds {usage.Bytes} bytes against a budget of {budget} bytes");
    }

    async Task CreateAsync(Read read, CancellationToken ct)
    {
        // A queued keyed request can survive its maker. The new kernel has already
        // swept that consumer's leases and will send no further ending for it.
        if (read.Sender?.Ended is not null) throw new CopyRefusedException("The copy's holder has ended.");
        var message = read.Message.Message;
        var ask = JsonSerializer.Deserialize<Request>(message.Body, Wire);
        var work = read.Sender is { Parent: null } sender && sender.Attrs["service"] is Value.Text("work");
        if (message.Kind == Take && work && ask is { Repository.Length: 0, Branch.Length: 0, Commit: null, Task.Length: > 0 })
        {
            await CreateRoomAsync(read, ask, ct);
            return;
        }
        if (ask is not { Repository.Length: > 0, Task.Length: > 0, Branch.Length: > 0 } ||
            (message.Kind == Proof ? ask.Commit is null : ask.Commit is not null))
            throw new ArgumentException("Name a repository, task, branch and, for a proof, commit");
        await CheckBudgetAsync(ct);
        var began = writes.Clock.GetTimestamp();
        var commit = await trees.ResolveAsync(ask.Repository, ask.Branch, ask.Commit, ct);
        var id = Guid.NewGuid().ToString("N");
        var branch = ask.Commit is null && !ask.Detached ? await trees.UnusedAsync(ask.Repository, $"daoris/{ask.Task}", ct) : null;
        var copy = new CopyLease(id, ask.Repository, ask.Task, $"{root}/{id}", branch, ask.Branch, commit);
        var state = new Occupant(copy);
        await RecordAsync(Reserved, state);
        try
        {
            var identity = await trees.MakeAsync(copy, ct);
            state = state with { Identity = identity };
            await RecordAsync(Reserved, state);
            var carried = await trees.PrepareAsync(copy, identity, ct);
            var task = message.Kind == Take && work;
            // Only a task's copy keeps its writer's ignored files, so only it needs the record of what was brought.
            if (task) state = state with { Brought = await CheckoutFiles.BroughtAsync(programs, copy, carried, ct) };
            await CheckBudgetAsync(ct);
            ct.ThrowIfCancellationRequested();
            await RecordAsync(Held, state with
            {
                Creation = writes.Clock.GetElapsedTime(began), TaskOwned = task, Holder = task ? null : read.Message.From,
            }, read);
        }
        catch
        {
            await CleanupAsync(id);
            throw;
        }
    }

    // A room is a folder of its own for work with no repository: no branch, commit or save. Its result travels in the
    // record, so returning it deletes the folder; the identity recorded at creation binds every step to that folder.
    async Task CreateRoomAsync(Read read, Request ask, CancellationToken ct)
    {
        await CheckBudgetAsync(ct);
        var began = writes.Clock.GetTimestamp();
        var id = Guid.NewGuid().ToString("N");
        var room = new CopyLease(id, "", ask.Task, $"{root}/{id}", null, "", "");
        var state = new Occupant(room);
        await RecordAsync(Reserved, state);
        try
        {
            Programs.Check(await programs.Hal.CreateFolderAsync(room.Path, writes.Deadline, cancel: ct));
            using (var files = await programs.OpenAsync(room.Path, ct))
                state = state with { Identity = (await files.StatAsync(""))?.Identity ?? throw new IOException($"No folder at {room.Path}") };
            // Recorded before anything else can fail, so a cancelled or interrupted creation is still cleaned up by its identity.
            await RecordAsync(Reserved, state);
            ct.ThrowIfCancellationRequested();
            await RecordAsync(Held, state with { Creation = writes.Clock.GetElapsedTime(began), TaskOwned = true }, read);
        }
        catch
        {
            await CleanupAsync(id);
            throw;
        }
    }

    async Task CleanupRoomAsync(string kind, Occupant state, CopyReturn result, CancellationToken ct)
    {
        var room = state.Copy;
        var trash = Worktrees.Trash(room);
        try
        {
            if (kind != Deleting && await trees.PresentAsync(room.Path, ct))
            {
                using (var files = await programs.OpenAsync(room.Path, ct))
                    if ((await files.StatAsync(""))?.Identity is not { } identity || identity != state.Identity)
                        throw new IOException($"A different folder is at {room.Path}");
                Programs.Check(await programs.Hal.MoveAsync(room.Path, trash, writes.Deadline, cancel: ct));
                await RecordAsync(Deleting, state);
                kind = Deleting;
            }
            if (await trees.PresentAsync(trash, ct))
                Programs.Check(await programs.Hal.DeleteAsync(trash, writes.Deadline, recursive: true, cancel: ct, identity: state.Identity));
            await RecordAsync(Removed, state with { Return = result with { Pending = null } });
        }
        catch (Exception failure)
        {
            await RecordAsync(kind, state with { Return = result with { Pending = failure.Message } });
        }
    }

    async Task<CopyReturn> ReleaseAsync(string id)
    {
        if (!occupants.TryGetValue(id, out var entry)) return new(id, null, []);
        if (entry.State.Return is { } report) return report;
        var pending = new CopyReturn(id, null, [], "Cleanup scheduled");
        await RecordAsync(Returning, entry.State with { Return = pending, Holder = null });
        return pending;
    }

    async Task CleanupAsync(string id)
    {
        if (occupants[id].Kind == Held) await ReleaseAsync(id);
        using var expiry = new CancellationTokenSource(writes.Lease * 0.9, writes.Clock);
        var ct = expiry.Token;
        var (kind, state) = occupants[id];
        var copy = state.Copy;
        var result = state.Return ?? new CopyReturn(id, null, []);
        if (copy.Repository.Length == 0)
        {
            await CleanupRoomAsync(kind, state, result, ct);
            return;
        }
        var trash = Worktrees.Trash(copy);
        try
        {
            var started = kind == Deleting;
            Worktrees.Save? before = null;
            if (!started && await trees.PresentAsync(copy.Path, ct))
            {
                var identity = await trees.VerifyAsync(copy, state.Identity, ct);
                state = state with { Identity = identity };
                before = await trees.SaveAsync(copy, state.TaskOwned, state.Brought ?? [], ct);
                if (!await KeepAsync(before)) return;
                await trees.MoveAsync(copy, identity, ct);
            }
            if (started || before is not null || await trees.PresentAsync(trash, ct))
            {
                var identity = state.Identity ?? throw new IOException($"Unknown directory at {trash}");
                if (!started)
                {
                    // A writer can finish during the move. Only the final save of the moved checkout authorizes deletion.
                    await trees.VerifyAsync(copy, identity, ct, aside: true);
                    var after = await trees.SaveAsync(copy with { Path = trash }, state.TaskOwned, state.Brought ?? [], ct, before);
                    if (!await KeepAsync(after)) return;
                    await trees.VerifyAsync(copy, identity, ct, aside: true);
                    await RecordAsync(Deleting, state);
                    kind = Deleting;
                }
                // A partial pass can remove .git. Hal still binds every pass to the recorded directory.
                await trees.DeleteAsync(copy, identity, ct);
            }
            else if (state.Identity is not null || state.Creation is not null)
                throw new IOException($"Missing checkout at {copy.Path} before a verified save");
            await trees.UnregisterAsync(copy, ct);
            if (state.Creation is null) await trees.UndoReservationAsync(copy, ct);
            else if (state.Proven is { } tip) await trees.RetireAsync(copy, tip, ct);
            await RecordAsync(Removed, state with { Return = result with { Pending = null }, Brought = null });
        }
        catch (Exception failure)
        {
            await RecordAsync(kind, state with { Return = result with { Pending = failure.Message } });
        }

        async Task<bool> KeepAsync(Worktrees.Save save)
        {
            result = save.Result;
            state = state with { Return = result };
            await RecordAsync(Saved, state);
            kind = Saved;
            return result.Pending is null;
        }
    }
}
