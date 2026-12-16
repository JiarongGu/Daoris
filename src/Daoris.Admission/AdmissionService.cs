using System.Text.Json;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Admission;

/// <summary>One taking group for all measured work. The bus call returns a ticket
/// immediately after the first look. No take or bus timer lives for the wait.</summary>
public sealed class AdmissionService
{
    public const string Ask = "admission.ask@1";
    const string Given = "admission.ticket@1", Refused = "admission.refused@1";
    public static Service Member { get; } = new("admission", [], [Ask], []);
    public static readonly TimeSpan Beat = TimeSpan.FromSeconds(1);
    readonly Channel<Ticket?> changes = Channel.CreateUnbounded<Ticket?>();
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
        using var timer = clock.CreateTimer(_ => changes.Writer.TryWrite(null), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        using var stopping = new CancellationTokenSource();
        try
        {
            var reading = handle.ReadAsync();
            var changed = changes.Reader.ReadAsync(stopping.Token).AsTask();
            var armed = false;
            while (true)
            {
                await Task.WhenAny(changed, reading).ConfigureAwait(false);
                using var bound = new CancellationTokenSource(lease, clock);
                if (changed.IsCompleted)
                {
                    var ticket = await changed.ConfigureAwait(false);
                    changed = changes.Reader.ReadAsync(stopping.Token).AsTask();
                    if (ticket is not null) await ReleaseAsync(ticket, bound.Token).ConfigureAwait(false);
                    else
                    {
                        armed = false;
                        await LookAsync(bound.Token).ConfigureAwait(false);
                    }
                }
                else
                {
                    if (await reading.ConfigureAwait(false) is not { } read) break;
                    await ServeAsync(read, bound.Token).ConfigureAwait(false);
                    reading = handle.ReadAsync();
                }
                if (armed == room.Waiting) continue;
                armed = room.Waiting;
                timer.Change(armed ? Beat : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            stopping.Cancel();
            changes.Writer.TryComplete();
            foreach (var ticket in room.All) ticket.Retire();
            costs.Dispose();
        }
    }

    Task LookAsync(CancellationToken until) => room.LookAsync(hal, clock.GetUtcNow() + lease, until);

    async Task ReleaseAsync(Ticket ticket, CancellationToken until)
    {
        room.Remove(ticket);
        try
        {
            await costs.LearnAsync(ticket, until).ConfigureAwait(false);
            await LookAsync(until).ConfigureAwait(false);
        }
        finally { ticket.Retire(); }
    }

    async Task ServeAsync(Read read, CancellationToken until)
    {
        using var attachment = read.Attachment;
        var message = read.Message.Message;
        if (!read.Request)
        {
            if (message.Kind == Kinds.ConsumerEnded && message.Attrs["consumer"] is Value.Number id)
                foreach (var ticket in room.All.Where(t => t.Owner == id.V)) ticket.Dispose();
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

        if (await costs.OpenAsync(hal, clock.GetUtcNow() + lease, until).ConfigureAwait(false) is { } why)
        {
            await handle.Acknowledge(read.Receipt, new Message(Refused, message.Subject) { Text = why }).ConfigureAwait(false);
            return;
        }
        var place = new Ticket(ask, read.Message.From!.Value, clock, t => changes.Writer.TryWrite(t));
        room.Add(place);
        await LookAsync(until).ConfigureAwait(false);
        var sent = await handle.Acknowledge(read.Receipt, new Message(Given, ask.Session), place).ConfigureAwait(false);
        if (sent.Verdict != Verdict.Admitted) place.Dispose();
    }
}
