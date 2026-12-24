using System.Diagnostics;
using System.Threading.Channels;
using Daoris.Hal.Protocol;

namespace Daoris.Admission;

/// <summary>Read the machine and the groups named, or nothing where the host cannot. Without a reading everything starts.</summary>
public delegate Task<MachineReading?> ReadLoad(string[] groups, CancellationToken until);

/// <summary>One queue for all measured work on a machine. One loop applies what came since its last look and then looks once, so many asks at a time
/// cost one reading. While something waits it looks again on every beat.</summary>
public sealed class Scheduler
{
    public static readonly TimeSpan Beat = TimeSpan.FromSeconds(1);

    abstract record Change;
    sealed record Woke : Change;
    sealed record Arrival(Ticket Ticket) : Change;
    sealed record Release(Ticket Ticket) : Change;
    sealed record Sample(Demand Ask, Cost Took) : Change;
    sealed record Gone(long Owner) : Change;
    sealed record Inspect(TaskCompletionSource<LoadReading?> Reply) : Change;

    readonly Channel<Change> changes = Channel.CreateUnbounded<Change>();
    readonly TimeProvider clock;
    readonly TimeSpan bound;
    readonly Costs costs;
    readonly Headroom room;

    /// <param name="bound">The longest one reading, or one read or write of the costs, may take.</param>
    /// <param name="show">Told why a session waits, and with none that it waits no longer.</param>
    public Scheduler(ReadLoad load, TimeProvider clock, TimeSpan bound, ICostStore? store = null, Action<string, RoomWait?>? show = null)
    {
        (this.clock, this.bound, costs) = (clock, bound, new(store));
        room = new(load, costs, clock, show);
    }

    internal static void Report(Exception error) => Trace.TraceError($"admission: {error}");

    /// <summary>Queue work. Await its grant, or its first look to know whether it has to wait.</summary>
    /// <param name="owner">Whoever answers for it. <see cref="Leave"/> lets go of everything an owner has.</param>
    public Ticket Ask(Demand ask, long owner = 0)
    {
        var ticket = Prepare(ask, owner);
        Enter(ticket);
        return ticket;
    }

    /// <summary>A ticket outside the queue, for a host that has to hand it over first. Its patience counts from now.</summary>
    public Ticket Prepare(Demand ask, long owner = 0) => !ask.IsComplete() ? throw new ArgumentException("The demand is incomplete.", nameof(ask))
        : new(ask, owner, room.Now, t => changes.Writer.TryWrite(new Release(t)), (of, took) => changes.Writer.TryWrite(new Sample(of, took)));

    /// <summary>Queue a prepared ticket. After the stop it is withdrawn.</summary>
    public void Enter(Ticket ticket)
    {
        if (!changes.Writer.TryWrite(new Arrival(ticket))) ticket.Retire();
    }

    public void Leave(long owner) => changes.Writer.TryWrite(new Gone(owner));

    /// <summary>The load and every place as they are now. It decides nothing.</summary>
    public Task<LoadReading?> InspectAsync(CancellationToken until)
    {
        var reply = new TaskCompletionSource<LoadReading?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!changes.Writer.TryWrite(new Inspect(reply))) throw new ObjectDisposedException(nameof(Scheduler));
        return reply.Task.WaitAsync(bound, clock, until);
    }

    /// <summary>Take nothing more. The loop then withdraws every ticket and ends.</summary>
    public void Stop() => changes.Writer.TryComplete();

    /// <summary>Decide until the stop. A fault leaves the waiters queued for the next beat.</summary>
    public async Task RunAsync()
    {
        using var timer = clock.CreateTimer(_ => changes.Writer.TryWrite(new Woke()), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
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

        while (await changes.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            var arrived = new List<Ticket>();
            var inspecting = new List<TaskCompletionSource<LoadReading?>>();
            bool look = false, early = false, learned = false, tried = false;
            // They are opened with the first arrival. Without them work starts from the estimates there are, and a later arrival tries again.
            async Task OpenAsync()
            {
                if (tried || costs.Opened) return;
                tried = true;
                var kept = costs.Any;
                learned |= await TryAsync(costs.OpenAsync).ConfigureAwait(false) && kept;
            }
            for (var left = changes.Reader.Count; left > 0 && changes.Reader.TryRead(out var change); left--)
                switch (change)
                {
                    // An early callback or one already queued when the timer moved.
                    case Woke when armed is null: break;
                    case Woke when room.Now < armed: early = true; break;
                    case Woke: armed = null; look = true; break;
                    case Arrival { Ticket: { Ended: false } ticket }:
                        await OpenAsync().ConfigureAwait(false);
                        room.Add(ticket);
                        arrived.Add(ticket);
                        look = true;
                        break;
                    case Release { Ticket: var ticket }: look |= room.Remove(ticket); break;
                    case Sample { Ask: var ask, Took: var took }:
                        await OpenAsync().ConfigureAwait(false);
                        costs.Learn(ask, took);
                        learned = true;
                        break;
                    case Gone { Owner: var owner }:
                        foreach (var ticket in room.All.Where(t => t.Owner == owner)) ticket.Dispose();
                        break;
                    case Inspect { Reply: var reply }: inspecting.Add(reply); break;
                }
            if (learned && costs.Opened) await TryAsync(costs.SaveAsync).ConfigureAwait(false);
            if (look || early)
                try
                {
                    var judged = room.Now;
                    try { if (look) judged = await BoundAsync(room.LookAsync).ConfigureAwait(false); }
                    finally
                    {
                        foreach (var ticket in arrived)
                            if (ticket is { Ask.NoWait: true, Estimate: null }) room.Remove(ticket);
                    }
                    Schedule(judged);
                }
                catch (Exception error)
                {
                    Report(error);
                    try { Schedule(room.Now); }
                    catch (Exception again) { Report(again); }
                }
                finally { foreach (var ticket in arrived) ticket.Looked(); }
            if (inspecting.Count == 0) continue;
            try
            {
                var reading = await BoundAsync(room.InspectAsync).ConfigureAwait(false);
                foreach (var reply in inspecting) reply.TrySetResult(reading);
            }
            catch (Exception error) { foreach (var reply in inspecting) reply.TrySetException(error); }
        }
        foreach (var ticket in room.All) ticket.Retire();
    }

    async Task<T> BoundAsync<T>(Func<CancellationToken, Task<T>> act)
    {
        using var limit = new CancellationTokenSource(bound, clock);
        return await act(limit.Token).ConfigureAwait(false);
    }

    async Task<bool> TryAsync(Func<CancellationToken, Task> act)
    {
        try
        {
            return await BoundAsync(async until =>
            {
                await act(until).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Report(error);
            return false;
        }
    }
}
