using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Admission;

/// <summary>The machine's one <see cref="Scheduler"/> as a member of the bus. It answers an ask with a queued ticket, reads the load through Hal, keeps
/// the costs in the home and lets go of what an ended consumer held. The scheduler decides outside the takes.</summary>
public sealed class AdmissionService
{
    public const string Ask = "admission.ask@1";
    const string Given = "admission.ticket@1", Refused = "admission.refused@1";
    public static Service Member { get; } = new("admission", [], [Ask], []);
    readonly Handle handle;
    readonly TimeProvider clock;
    readonly CostFile costs;
    readonly Scheduler scheduler;

    AdmissionService(Handle handle, string home, TimeSpan lease, TimeProvider clock, Action<string, RoomWait?>? show)
    {
        (this.handle, this.clock) = (handle, clock);
        var hal = new HalClient(handle);
        DateTimeOffset By() => clock.GetUtcNow() + lease;
        costs = new(hal, $"{home.TrimEnd('/')}/admission", By);
        scheduler = new(async (groups, until) => (await hal.LoadAsync(groups, By(), until).ConfigureAwait(false)).OrThrow(), clock, lease, costs, show);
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
        var deciding = scheduler.RunAsync();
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
            scheduler.Stop();
            await deciding.ConfigureAwait(false);
            costs.Dispose();
        }
    }

    static void Report(Exception error) => System.Diagnostics.Trace.TraceError($"admission: {error}");

    public Task<LoadReading?> InspectAsync(CancellationToken until) => scheduler.InspectAsync(until);

    async Task ServeAsync(Read read)
    {
        using var attachment = read.Attachment;
        var message = read.Message.Message;
        if (!read.Request)
        {
            if (message.Kind == Kinds.ConsumerEnded && message.Attrs["consumer"] is Value.Number id) scheduler.Leave((long)id.V);
            await AnswerAsync(read.Receipt).ConfigureAwait(false);
            return;
        }
        Demand? ask = null;
        try { if (message.Kind == Ask) ask = JsonSerializer.Deserialize<Demand>(message.Body, JsonSerializerOptions.Web); }
        catch (JsonException) { }
        // The gate judged the attributes, so they must say what the body says.
        if (ask?.IsComplete() != true || message.Subject != ask.Session || message.Attrs["kind"] != Value.Of(ask.Kind)
            || message.Attrs["repository"] != Value.Of(ask.Repository) || message.Attrs["key"] != Value.Of(ask.Key))
        {
            await AnswerAsync(read.Receipt, new Message(Refused, message.Subject) { Text = "invalid admission request" }).ConfigureAwait(false);
            return;
        }
        await AnswerAsync(read.Receipt, new Message(Given, ask.Session), scheduler.Prepare(ask, read.Message.From!.Value)).ConfigureAwait(false);
    }

    async Task AnswerAsync(long receipt, Message? reply = null, Ticket? place = null)
    {
        try
        {
            var sent = await handle.Acknowledge(receipt, reply, place).ConfigureAwait(false);
            if (sent.Verdict == Verdict.Admitted)
            {
                if (place is not null) scheduler.Enter(place);
                return;
            }
        }
        catch (Exception error) { Report(error); }
        place?.Dispose();
        // A rolled-back answer still occupies the group's only take.
        await handle.GiveBack(receipt, clock.GetUtcNow()).ConfigureAwait(false);
    }
}
