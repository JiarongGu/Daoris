using System.Text.Json;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Admission;

/// <summary>One taking group for all measured work. The bus answers with a queued ticket.
/// Looks run in posting order, outside the takes.</summary>
public sealed class AdmissionService
{
    public const string Ask = "admission.ask@1";
    const string Given = "admission.ticket@1", Refused = "admission.refused@1";
    public static Service Member { get; } = new("admission", [], [Ask], []);
    public static readonly TimeSpan Beat = TimeSpan.FromSeconds(1);
    abstract record Change;
    sealed record Arrival(Ticket Ticket) : Change;
    sealed record Release(Ticket Ticket) : Change;
    sealed record Sample(string Key, Cost Cost) : Change;
    sealed record Ended(long Owner) : Change;
    sealed record Inspect(TaskCompletionSource<LoadReading?> Reply) : Change;
    readonly Channel<Change?> changes = Channel.CreateUnbounded<Change?>();
    readonly Handle handle;
    readonly TimeProvider clock;
    readonly TimeSpan lease;
    readonly HalClient hal;
    readonly Costs costs;
    readonly Headroom room;

    AdmissionService(Handle handle, string home, TimeSpan lease, TimeProvider clock, Action<string, RoomWait?>? show)
    {
        this.handle = handle;
        this.lease = lease;
        this.clock = clock;
        hal = new(handle);
        costs = new($"{home.TrimEnd('/')}/admission");
        room = new(costs, clock, show);
    }

    public static async Task<AdmissionService> OpenAsync(Handle handle, string home, TimeSpan lease, TimeProvider clock,
        CancellationToken until, Action<string, RoomWait?>? show = null)
    {
        await handle.DeclareAndJoinAsync(Member.Name, [Ask, Kinds.ConsumerEnded], 1, lease, until: until).ConfigureAwait(false);
        return new(handle, home, lease, clock, show);
    }

    public static async Task<Ticket> AskAsync(Handle caller, Demand ask, DateTimeOffset deadline, CancellationToken until, long? forReceipt = null)
    {
        var answer = await caller.CallAsync(new Message(Ask, ask.Session)
        {
            Request = true, Deadline = deadline, Body = JsonSerializer.Serialize(ask, JsonSerializerOptions.Web),
            Attrs = Attrs.None.With("kind", ask.Kind).With("repository", ask.Repository).With("key", ask.Key),
        }, cancel: until, forReceipt: forReceipt).ConfigureAwait(false);
        if (answer.Reply?.Message.Kind == Given && answer.Attachment is Ticket ticket) return ticket;
        answer.Attachment?.Dispose();
        until.ThrowIfCancellationRequested();
        if (forReceipt is not null && answer is { Seq: 0, Word: Kinds.Refused })
            throw new ArgumentException(answer.Reason);
        throw new InvalidOperationException($"admission refused: {answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word}");
    }

    public async Task RunAsync()
    {
        var judging = JudgeAsync();
        try
        {
            while (await handle.ReadAsync().ConfigureAwait(false) is { } read)
            {
                try { await ServeAsync(read).ConfigureAwait(false); }
                catch (Exception error) { Report(error); }
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            changes.Writer.TryComplete();
            await judging.ConfigureAwait(false);
            foreach (var ticket in room.All) ticket.Retire();
            costs.Dispose();
        }
    }

    static void Report(Exception error) => System.Diagnostics.Trace.TraceError($"admission: {error}");

    public Task<LoadReading?> InspectAsync(CancellationToken until)
    {
        var reply = new TaskCompletionSource<LoadReading?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!changes.Writer.TryWrite(new Inspect(reply))) throw new ObjectDisposedException(nameof(AdmissionService));
        return reply.Task.WaitAsync(lease, clock, until);
    }

    // The judge opens costs on the first arrival. The taker keeps answering through the read and later loads.
    async Task JudgeAsync()
    {
        using var timer = clock.CreateTimer(_ => changes.Writer.TryWrite(null), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        TimeSpan? armed = null;
        void Arm(TimeSpan? next)
        {
            var left = next - room.Now;
            timer.Change(left < TimeSpan.Zero ? TimeSpan.Zero : left ?? Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            armed = next;
        }
        void Schedule(TimeSpan judged)
        {
            var next = room.Next(judged);
            // Preserve an earlier beat still ahead of the judgement, even if publishing waits crossed it.
            Arm(armed > judged && armed < next ? armed : next);
        }

        await foreach (var change in changes.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            Ticket? place = null;
            try
            {
                if (change is null)
                {
                    // An early callback or one already queued when the timer moved.
                    if (armed is null) continue;
                    if (room.Now < armed) { Arm(armed); continue; }
                    armed = null;
                }
                using var bound = new CancellationTokenSource(lease, clock);
                var deadline = clock.GetUtcNow() + lease;
                switch (change)
                {
                    case Inspect inspect:
                        try { inspect.Reply.TrySetResult(await room.InspectAsync(hal, deadline, bound.Token).ConfigureAwait(false)); }
                        catch (Exception e) { inspect.Reply.TrySetException(e); }
                        continue;
                    case Sample sample:
                        await costs.LearnAsync(sample.Key, sample.Cost, bound.Token).ConfigureAwait(false);
                        continue;
                    case Ended ended:
                        foreach (var ticket in room.All.Where(t => t.Owner == ended.Owner)) ticket.Dispose();
                        continue;
                    case Arrival arrival:
                        if (arrival.Ticket.Ended) continue;
                        await costs.OpenAsync(hal, deadline, bound.Token).ConfigureAwait(false);
                        place = arrival.Ticket;
                        room.Add(place);
                        break;
                    case Release release:
                        room.Remove(release.Ticket);
                        break;
                }
                TimeSpan judged;
                try { judged = await room.LookAsync(hal, deadline, bound.Token).ConfigureAwait(false); }
                finally
                {
                    if (place is { Ask.NoWait: true, Estimate: null }) room.Remove(place);
                }
                Schedule(judged);
            }
            catch (Exception error)
            {
                Report(error);
                if (place is null && change is Arrival failed) failed.Ticket.Retire();
                if (change is Sample) continue;
                try { Schedule(room.Now); }
                catch (Exception retry) { Report(retry); }
            }
            finally { place?.Looked(); }
        }
    }

    async Task ServeAsync(Read read)
    {
        using var attachment = read.Attachment;
        var message = read.Message.Message;
        if (!read.Request)
        {
            if (message.Kind == Kinds.ConsumerEnded && message.Attrs["consumer"] is Value.Number id)
                changes.Writer.TryWrite(new Ended((long)id.V));
            await AnswerAsync(read.Receipt).ConfigureAwait(false);
            return;
        }
        Demand? ask = null;
        try { if (message.Kind == Ask) ask = JsonSerializer.Deserialize<Demand>(message.Body, JsonSerializerOptions.Web); }
        catch (JsonException) { }
        if (ask is not { Kind: Demand.SessionKind or Demand.ProgramKind, Key.Length: > 0, Repository: not null, Session.Length: > 0 }
            || ask.Estimate is { Memory: < 0 } or { Processors: < 0 } || ask.Span <= TimeSpan.Zero || ask.Span > TimeSpan.MaxValue / 3
            || message.Subject != ask.Session || message.Attrs["kind"] != Value.Of(ask.Kind)
            || message.Attrs["repository"] != Value.Of(ask.Repository) || message.Attrs["key"] != Value.Of(ask.Key))
        {
            await AnswerAsync(read.Receipt, new Message(Refused, message.Subject) { Text = "invalid admission request" }).ConfigureAwait(false);
            return;
        }

        var place = new Ticket(ask, read.Message.From!.Value, room.Now, t => changes.Writer.TryWrite(new Release(t)),
            (key, cost) => changes.Writer.TryWrite(new Sample(key, cost)));
        await AnswerAsync(read.Receipt, new Message(Given, ask.Session), place).ConfigureAwait(false);
    }

    async Task AnswerAsync(long receipt, Message? reply = null, Ticket? place = null)
    {
        try
        {
            var sent = await handle.Acknowledge(receipt, reply, place).ConfigureAwait(false);
            if (sent.Verdict == Verdict.Admitted)
            {
                if (place is not null && !changes.Writer.TryWrite(new Arrival(place))) place.Retire();
                return;
            }
        }
        catch (Exception error) { Report(error); }
        place?.Retire();
        // A rolled-back answer still occupies the group's only take.
        await handle.GiveBack(receipt, clock.GetUtcNow()).ConfigureAwait(false);
    }
}
