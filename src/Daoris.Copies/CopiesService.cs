using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>One taking group serializes reservations against the machine's disk budget.
/// Only the committed hand-off leaves a copy in the caller's care.</summary>
public sealed partial class CopiesService
{
    sealed record Request(string Repository, string Task, string Branch, string? Commit, string? Line, bool Detached, string? Lease = null);
    sealed record Release(string Id);
    sealed record Compare(string Head);
    sealed record Occupant(CopyLease Copy, string? Identity = null, CopyReturn? Return = null, TimeSpan? Creation = null,
        long? Holder = null, bool TaskOwned = false, LandResult? Prepared = null, string? Proven = null,
        string[]? Brought = null);

    readonly Dictionary<string, (string Kind, Occupant State)> occupants = [];
    readonly RecordWrites writes;
    readonly HalClient hal;
    readonly Inbox inbox;
    readonly GitPrograms git;
    readonly RepositoryCalls repositories;
    readonly Folders folders;
    readonly Registration registration;
    readonly CopyFiles browser;
    readonly Worktrees trees;
    readonly Saves saves;
    readonly Projects projects;
    readonly string root;
    readonly Func<string, string?>? nativeSite;
    readonly long budget;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;

    CopiesService(RecordWrites writes, string home, long budget, ProgramEnvironment? handed, Func<string, string> portable, Func<string, string?>? nativeSite)
    {
        this.writes = writes;
        this.nativeSite = nativeSite;
        this.budget = budget;
        root = $"{home.TrimEnd('/')}/copies";
        inbox = new(writes);
        var programs = new ProgramCalls(writes, inbox.ToldAsync);
        hal = programs.Hal;
        git = new(programs, handed, CopySettings.For, nativeSite: nativeSite);
        repositories = new(git);
        folders = new(hal, writes, portable);
        registration = new(folders);
        browser = new(portable);
        trees = new(folders, registration, git, repositories, writes);
        saves = new(folders, registration, git, repositories, writes);
        projects = new(folders, git, repositories, writes, $"{home.TrimEnd('/')}/projects");
    }

    public static async Task<CopiesService> OpenAsync(Handle handle, string home, long budget, TimeSpan lease, TimeProvider clock,
        CancellationToken until, ProgramEnvironment? handed, Func<string, string> portable, Func<string, string?>? nativeSite = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var service = new CopiesService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), home, budget, handed, portable, nativeSite);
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
            while (await NextAsync() is { } read)
            {
                if (!read.Request || read.Group is null)
                {
                    if (read.Message is { From: null, Message.Kind: Kinds.ConsumerEnded } ended &&
                        ended.Message.Attrs["consumer"] is Value.Number holder)
                        foreach (var (_, state) in occupants.Values.Where(o => o.State.Holder == (long)holder.V).ToArray())
                            await CleanupAsync(state.Copy.Id);
                    await inbox.NoticeAsync(read);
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
                        await CreateAsync(read, id => cleanup = id, ct, bound.Token);
                        continue;
                    }
                    if (message.Kind == Candidate && JsonSerializer.Deserialize<Request>(message.Body, Wire)
                        is { Repository.Length: > 0, Branch.Length: > 0, Line.Length: > 0 } source)
                    {
                        var repo = source.Repository;
                        var commit = await repositories.ResolveAsync(repo, source.Branch, null, ct);
                        var head = await repositories.ResolveAsync(repo, source.Line, null, ct);
                        var tree = await Tree(repo, commit, ct);
                        reply = Answer(message.Subject, new CandidateSource(commit, tree, head,
                            await CheckoutFiles.DeclarationAsync(repositories, repo, head, ct))
                            { Left = source.Lease is { } lease ? await LeftAsync(lease, source.Branch, commit, ct) : null });
                    }
                    else if (message.Kind == Browse && JsonSerializer.Deserialize<BrowseRequest>(message.Body, Wire) is { } browse)
                    {
                        var page = await BrowseAsync(browse, ct);
                        reply = Answer(message.Subject, new { page.Stamp, page.Issue, page.Base, page.Candidate, page.Head });
                        live = new(page);
                    }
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
                    // Git and the file system say only that they were stopped.
                    var why = error is OperationCanceledException && bound.IsCancellationRequested
                        ? $"This took longer than the {(int)(writes.Lease * 0.9).TotalMinutes} minutes one request has." : error.Message;
                    reply = new(Refused, message.Subject) { Text = why, Attrs = Attrs.None.With("code", Code(error)) };
                }
                // Clearing a checkout can outlast what is left of the request, and the reason would be lost with it.
                await writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt, reply, live));
                if (cleanup is not null) await CleanupAsync(cleanup);
            }
        }
        catch (ObjectDisposedException) { }
    }

    // Whether a repository is read in this process is decided again for each request.
    Task<Read?> NextAsync()
    {
        repositories.Release();
        return inbox.NextAsync();
    }

    static Message Answer(string subject, object body) => new(Done, subject) { Body = JsonSerializer.Serialize(body, Wire) };

    static string Code(Exception error) => error switch
    {
        CopyRefusedException { Code: { } code } => code,
        ArgumentException or JsonException => CopyRefusedException.Invalid,
        _ => CopyRefusedException.Failed,
    };

    Task<LeftOut> LeftAsync(string lease, string branch, string tip, CancellationToken ct) =>
        occupants.TryGetValue(lease, out var held) && held.Kind == Held && held.State.Copy.Branch == branch
            ? trees.LeftAsync(held.State.Copy, held.State.Identity!, tip, ct)
            : throw new ArgumentException($"The checkout of {branch} is no longer held.");

    async Task<Inspection> InspectAsync(string id, string head, long? owner, CancellationToken ct)
    {
        if (!occupants.TryGetValue(id, out var entry) || entry.Kind != Held || entry.State.Holder != owner ||
            entry.State.Copy is not { Branch: null } proof || head.Length != proof.Commit.Length || !head.All(char.IsAsciiHexDigit))
            return new(false, null, "Expected a held proof and a destination commit.");
        try
        {
            await trees.CheckAsync(proof, entry.State.Identity!, ct, reading: true);
            var (patch, change) = await repositories.ProposalAsync(proof.Path, head, proof.Commit, ct);
            return new(true, patch, null, change);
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
        using var files = await folders.OpenAsync(root, ct);
        var bytes = await CheckoutFiles.BytesAsync(files, ct);
        // A site's home is shared with other installations. Count just our own reservations there, even after a move to trash.
        foreach (var (kind, state) in occupants.Values)
        {
            var copy = state.Copy;
            if (kind == Removed || copy.Path == $"{root}/{copy.Id}") continue;
            var path = await folders.PresentAsync(copy.Path, ct) ? copy.Path : Folders.Trash(copy);
            using var external = await folders.OpenAsync(path, ct);
            bytes = checked(bytes + await CheckoutFiles.BytesAsync(external, ct));
        }
        return new(bytes, budget);
    }

    async Task CheckBudgetAsync(CancellationToken ct)
    {
        var usage = await UsageAsync(ct);
        if (usage.Bytes > budget)
            throw new CopyRefusedException($"Copies holds {usage.Bytes} bytes against a budget of {budget} bytes") { Code = CopyRefusedException.Full };
    }

    // Whatever keeps it from being handed over, the caller clears what was `begun`.
    async Task CreateAsync(Read read, Action<string> begun, CancellationToken ct, CancellationToken expired)
    {
        // A queued keyed request can survive its maker. The new kernel has already
        // swept that consumer's leases and will send no further ending for it. That is
        // no fault of the request: whoever took the maker's place can send its own.
        if (read.Sender?.Ended is not null) throw new CopyRefusedException("The copy's holder has ended.") { Code = CopyRefusedException.Failed };
        var message = read.Message.Message;
        var ask = JsonSerializer.Deserialize<Request>(message.Body, Wire);
        var work = read.Sender is { Parent: null } sender && sender.Attrs["service"] is Value.Text("work");
        var task = message.Kind == Take && work;
        var room = task && ask is { Repository.Length: 0, Branch.Length: 0, Commit: null, Task.Length: > 0 };
        if (ask is null || !room && (ask is not { Repository.Length: > 0, Task.Length: > 0, Branch.Length: > 0 } ||
            (message.Kind == Proof ? ask.Commit is null : ask.Commit is not null)))
            throw new ArgumentException("Name a repository, task, branch and, for a proof, commit");
        await CheckBudgetAsync(ct);
        var began = writes.Clock.GetTimestamp();
        var commit = room ? "" : await repositories.ResolveAsync(ask.Repository, ask.Branch, ask.Commit, ct);
        var id = Guid.NewGuid().ToString("N");
        var branch = !room && ask.Commit is null && !ask.Detached ? await trees.UnusedAsync(ask.Repository, $"daoris/{ask.Task}", ct) : null;
        var place = root;
        string? there = null;
        if (!room && nativeSite is not null)
        {
            var folder = await GitRoot.ResolveAsync(hal, ask.Repository, writes.Deadline, ct);
            if (nativeSite(folder) is { } site)
                (place, there) = await SiteCopies.FolderAsync(hal, site, folder, writes.Deadline, ct);
        }
        var copy = new CopyLease(id, ask.Repository, ask.Task, $"{place}/{id}", branch, ask.Branch, commit);
        var state = new Occupant(copy);
        await RecordAsync(Reserved, state);
        begun(id);
        var identity = room ? await folders.MakeAsync(copy.Path, ct) : await trees.MakeAsync(copy, ct);
        state = state with { Identity = identity };
        await RecordAsync(Reserved, state);
        if (!room)
        {
            var carried = await CheckoutFiles.PrepareAsync(folders, git, repositories, copy, there, ct, expired);
            await trees.CheckAsync(copy, identity, ct);
            // Only a task's checkout keeps its writer's ignored files.
            if (task) state = state with { Brought = await CheckoutFiles.BroughtAsync(folders, git, copy, carried, ct) };
            await CheckBudgetAsync(ct);
        }
        ct.ThrowIfCancellationRequested();
        await RecordAsync(Held, state with
        {
            Creation = writes.Clock.GetElapsedTime(began), TaskOwned = task, Holder = task ? null : read.Message.From,
        }, read);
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
        var trash = Folders.Trash(copy);
        try
        {
            // A plain room's result is in the record. Only a checkout needs a save and a registration.
            if (copy.IsRoom)
            {
                if (kind != Deleting && await folders.PresentAsync(copy.Path, ct))
                {
                    await folders.IdentityAsync(copy.Path, Identity(), ct);
                    await folders.MoveAsideAsync(copy, ct);
                    await RecordAsync(Deleting, state);
                    kind = Deleting;
                }
                if (await folders.PresentAsync(trash, ct)) await folders.DeleteAsync(copy, Identity(), ct);
            }
            else if (!await RetireCheckoutAsync()) return;
            await RecordAsync(Removed, state with { Return = result with { Pending = null }, Brought = null });
        }
        catch (Exception failure)
        {
            await RecordAsync(kind, state with { Return = result with { Pending = failure.Message } });
        }

        string Identity() => state.Identity ?? throw new IOException($"Unknown directory at {trash}");

        async Task<bool> RetireCheckoutAsync()
        {
            var started = kind == Deleting;
            Save? before = null;
            if (!started && await folders.PresentAsync(copy.Path, ct))
            {
                var identity = await registration.VerifyAsync(copy, state.Identity, ct);
                state = state with { Identity = identity };
                before = await saves.SaveAsync(copy, state.TaskOwned, state.Brought ?? [], ct);
                if (!await KeepAsync(before)) return false;
                await registration.VerifyAsync(copy, identity, ct);
                await folders.MoveAsideAsync(copy, ct);
            }
            if (started || before is not null || await folders.PresentAsync(trash, ct))
            {
                var identity = Identity();
                if (!started)
                {
                    // A writer can finish during the move. Only the final save of the moved checkout authorizes deletion.
                    await registration.VerifyAsync(copy, identity, ct, aside: true);
                    var after = await saves.SaveAsync(copy, state.TaskOwned, state.Brought ?? [], ct, before, aside: true);
                    if (!await KeepAsync(after)) return false;
                    await registration.VerifyAsync(copy, identity, ct, aside: true);
                    await RecordAsync(Deleting, state);
                    kind = Deleting;
                }
                // A partial pass can remove .git. Hal still binds every pass to the recorded directory.
                await folders.DeleteAsync(copy, identity, ct);
            }
            else if (state.Identity is not null || state.Creation is not null)
                throw new IOException($"Missing checkout at {copy.Path} before a verified save");
            await trees.UnregisterAsync(copy, ct);
            if (state.Creation is null) await trees.UndoReservationAsync(copy, ct);
            else if (state.Proven is { } tip) await trees.RetireAsync(copy, tip, ct);
            return true;
        }

        async Task<bool> KeepAsync(Save save)
        {
            result = save.Result;
            state = state with { Return = result };
            await RecordAsync(Saved, state);
            kind = Saved;
            return result.Pending is null;
        }
    }
}
