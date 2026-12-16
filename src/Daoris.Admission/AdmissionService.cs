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

    public static async Task<Ticket> AskAsync(Handle caller, Demand ask, DateTimeOffset deadline, CancellationToken until)
    {
        var answer = await caller.CallAsync(new Message(Ask, ask.Session)
        {
            Request = true, Deadline = deadline, Body = JsonSerializer.Serialize(ask, JsonSerializerOptions.Web),
            Attrs = Attrs.None.With("kind", ask.Kind).With("repository", ask.Repository).With("key", ask.Key),
        }, cancel: until).ConfigureAwait(false);
        if (answer.Reply?.Message.Kind == Given && answer.Attachment is Ticket ticket) return ticket;
        answer.Attachment?.Dispose();
        until.ThrowIfCancellationRequested();
        throw new InvalidOperationException($"admission refused: {answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word}");
    }

    public async Task RunAsync()
    {
        var judging = JudgeAsync();
        try
        {
            while (await handle.ReadAsync().ConfigureAwait(false) is { } read)
            {
                using var bound = new CancellationTokenSource(lease, clock);
                try { await ServeAsync(read, bound.Token).ConfigureAwait(false); }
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

    // One reader owns the queue and the learned costs. The taker can keep answering during a slow load.
    async Task JudgeAsync()
    {
        using var timer = clock.CreateTimer(_ => changes.Writer.TryWrite(null), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        TimeSpan? armed = null;
        await foreach (var change in changes.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (change is null)
            {
                // A callback may already be queued when a fault moves the timer.
                if (armed is null) continue;
                var left = armed.Value - room.Now;
                if (left > TimeSpan.Zero)
                {
                    timer.Change(left, Timeout.InfiniteTimeSpan);
                    continue;
                }
                armed = null;
            }
            using var bound = new CancellationTokenSource(lease, clock);
            var faulted = false;
            try
            {
                switch (change)
                {
                    case Sample sample:
                        await costs.LearnAsync(sample.Key, sample.Cost, bound.Token).ConfigureAwait(false);
                        continue;
                    case Ended ended:
                        foreach (var ticket in room.All.Where(t => t.Owner == ended.Owner)) ticket.Dispose();
                        continue;
                    case Arrival arrival:
                        if (arrival.Ticket.Ended) continue;
                        room.Add(arrival.Ticket);
                        break;
                    case Release release:
                        room.Remove(release.Ticket);
                        break;
                }
                await room.LookAsync(hal, clock.GetUtcNow() + lease, bound.Token).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                Report(error);
                if (change is Sample) continue;
                faulted = true;
            }
            var place = (change as Arrival)?.Ticket;
            if (place is { Ask.NoWait: true, Estimate: null }) room.Remove(place);
            var now = room.Now;
            var next = room.Next(now, faulted);
            if (!faulted && armed < next) next = armed;
            if (armed != next)
            {
                armed = next;
                timer.Change(next - now ?? Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
            place?.Looked();
        }
    }

    async Task ServeAsync(Read read, CancellationToken until)
    {
        using var attachment = read.Attachment;
        var message = read.Message.Message;
        if (!read.Request)
        {
            if (message.Kind == Kinds.ConsumerEnded && message.Attrs["consumer"] is Value.Number id)
                changes.Writer.TryWrite(new Ended((long)id.V));
            await handle.Acknowledge(read.Receipt).ConfigureAwait(false);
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
            await handle.Acknowledge(read.Receipt, new Message(Refused, message.Subject) { Text = "invalid admission request" }).ConfigureAwait(false);
            return;
        }

        string? why;
        try { why = await costs.OpenAsync(hal, clock.GetUtcNow() + lease, until).ConfigureAwait(false); }
        catch (Exception error) { Report(error); why = "could not open admission costs"; }
        if (why is not null)
        {
            await handle.Acknowledge(read.Receipt, new Message(Refused, message.Subject) { Text = why }).ConfigureAwait(false);
            return;
        }
        var place = new Ticket(ask, read.Message.From!.Value, room.Now, t => changes.Writer.TryWrite(new Release(t)),
            (key, cost) => changes.Writer.TryWrite(new Sample(key, cost)));
        var sent = await handle.Acknowledge(read.Receipt, new Message(Given, ask.Session), place).ConfigureAwait(false);
        if (sent.Verdict == Verdict.Admitted) changes.Writer.TryWrite(new Arrival(place));
        else place.Retire();
    }
}
