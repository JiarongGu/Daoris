using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>One taking group serializes reservations against the machine's disk budget.
/// Only the committed hand-off leaves a copy in the caller's care.</summary>
public sealed partial class CopiesService
{
    sealed record Request(string Repository, string Task, string Branch, string? Commit);
    sealed record Release(string Id);
    sealed record Occupant(CopyLease Copy, string? Identity = null, CopyReturn? Return = null, string? Head = null, TimeSpan? Creation = null);

    readonly Dictionary<string, (string Kind, Occupant State)> occupants = [];
    readonly RecordWrites writes;
    readonly Programs programs;
    readonly Worktrees trees;
    readonly string root;
    readonly long budget;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;

    CopiesService(RecordWrites writes, string home, long budget, string? path)
    {
        this.writes = writes;
        this.budget = budget;
        root = $"{home.TrimEnd('/')}/copies";
        programs = new(writes, path);
        trees = new(programs, writes);
    }

    public static async Task<CopiesService> OpenAsync(Handle handle, string home, long budget, TimeSpan lease, TimeProvider clock,
        CancellationToken until, string? path = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var service = new CopiesService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), home, budget, path);
        const string watch = "copies.facts";
        var through = await handle.DeclareAndJoinAsync(watch, Member.Publications, fromStart: true, until);
        while (await handle.ReadThroughAsync(watch, through).WaitAsync(until) is { } read)
        {
            var message = read.Message.Message;
            service.Fold(message.Kind, JsonSerializer.Deserialize<Occupant>(message.Body, Wire)!);
        }
        await handle.SendAdmittedAsync(new(Kinds.GroupLeave, watch)
        {
            Body = JsonSerializer.Serialize(new { group = watch, consumer = handle.Consumer }),
        });
        // No other request can arrive during recovery. A failed external act stays owed.
        foreach (var (kind, state) in service.occupants.Values.ToArray())
        {
            if (kind is Held or Removed) continue;
            using var expiry = new CancellationTokenSource(lease, clock);
            using var recovering = CancellationTokenSource.CreateLinkedTokenSource(until, expiry.Token);
            await service.ReleaseAsync(state.Copy.Id, recovering.Token);
            until.ThrowIfCancellationRequested();
        }
        await handle.DeclareAndJoinAsync(Member.Name, Member.Served, 1, lease, until: until);
        return service;
    }

    public async Task RunAsync()
    {
        try
        {
            while (await writes.Handle.ReadAsync() is { } read)
            {
                if (!read.Request || read.Group is null) { await programs.Notice(read); continue; }
                using var attachment = read.Attachment;
                using var bound = new CancellationTokenSource(writes.Lease * 0.9, writes.Clock);
                using var working = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, bound.Token);
                var message = read.Message.Message;
                Message reply;
                try
                {
                    var ct = working.Token;
                    if (message.Kind is Take or Proof)
                    {
                        await CreateAsync(read, ct);
                        continue;
                    }
                    reply = message.Kind switch
                    {
                        Return when JsonSerializer.Deserialize<Release>(message.Body, Wire) is { Id.Length: > 0 } give =>
                            Answer(message.Subject, await ReleaseAsync(give.Id, bound.Token)),
                        Usage => Answer(message.Subject, await UsageAsync(ct)),
                        _ => throw new ArgumentException("Invalid Copies request"),
                    };
                }
                catch (Exception error)
                {
                    reply = new(Refused, message.Subject) { Text = error.Message };
                }
                await writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt, reply));
            }
        }
        catch (ObjectDisposedException) { }
    }

    static Message Answer(string subject, object body) => new(Done, subject) { Body = JsonSerializer.Serialize(body, Wire) };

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
        var message = read.Message.Message;
        var ask = JsonSerializer.Deserialize<Request>(message.Body, Wire);
        if (ask is not { Repository.Length: > 0, Task.Length: > 0, Branch.Length: > 0 } ||
            (message.Kind == Proof ? ask.Commit is null : ask.Commit is not null))
            throw new ArgumentException("Name a repository, task, branch and, for a proof, commit");
        await CheckBudgetAsync(ct);
        var began = writes.Clock.GetTimestamp();
        var commit = await trees.ResolveAsync(ask.Repository, ask.Branch, ask.Commit, ct);
        var id = Guid.NewGuid().ToString("N");
        var copy = new CopyLease(id, ask.Repository, ask.Task, $"{root}/{id}", ask.Commit is null ? $"daoris/{ask.Task}" : null, ask.Branch, commit);
        var state = new Occupant(copy);
        await RecordAsync(Reserved, state);
        try
        {
            var identity = await trees.MakeAsync(copy, ct);
            await CheckBudgetAsync(ct);
            ct.ThrowIfCancellationRequested();
            await RecordAsync(Held, state with { Identity = identity, Creation = writes.Clock.GetElapsedTime(began) }, read);
        }
        catch
        {
            await ReleaseAsync(id, ct);
            throw;
        }
    }

    async Task<CopyReturn> ReleaseAsync(string id, CancellationToken ct)
    {
        if (!occupants.TryGetValue(id, out var entry)) return new(id, null, []);
        var (kind, state) = entry;
        if (kind == Removed) return state.Return!;
        var copy = state.Copy;
        var result = state.Return ?? new(id, null, []);
        try
        {
            if (kind == Held) await RecordAsync(Returning, state);
            // A failed rename left a writable checkout. Save it again, even if the previous attempt was clean.
            if (kind != Saved || await trees.PresentAsync(copy.Path, ct))
            {
                if (kind == Reserved && !await trees.PresentAsync(copy.Path, ct))
                {
                    await RecordAsync(Removed, state with { Return = result });
                    return result;
                }
                var identity = await trees.VerifyAsync(copy, state.Identity, ct);
                var saved = await trees.SaveAsync(copy, ct);
                result = saved.Result;
                state = state with { Identity = identity, Return = result, Head = saved.Head };
                await RecordAsync(Saved, state);
            }
            await trees.RemoveAsync(copy, state.Identity!, state.Head!, ct);
            await RecordAsync(Removed, state);
            return result;
        }
        catch (Exception failure)
        {
            return result with { Pending = failure.Message };
        }
    }
}
