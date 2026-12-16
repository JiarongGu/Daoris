using Daoris.Hal.Protocol;

namespace Daoris.Admission;

/// <summary>One reading can grant several tickets. A new counter interval absorbs the
/// last grants' processor use. Available memory already excludes live allocations.</summary>
sealed class Headroom(Costs costs, TimeProvider clock, Action<string, RoomWait?>? show)
{
    readonly List<Ticket> waiting = [];
    readonly Dictionary<Ticket, Cost> held = [];
    readonly HashSet<Ticket> fresh = [];
    MachineReading? previous;
    double idle;

    public bool Waiting => waiting.Count != 0;
    public IEnumerable<Ticket> All => held.Keys.Concat(waiting);

    public void Add(Ticket ticket) => waiting.Add(ticket);

    public void Remove(Ticket ticket)
    {
        held.Remove(ticket);
        fresh.Remove(ticket);
        waiting.Remove(ticket);
        Explain(ticket, null);
    }

    void Explain(Ticket ticket, RoomWait? why)
    {
        if (ticket.Wait == why) return;
        ticket.Waiting(why);
        if (ticket.Ask.Kind == Demand.SessionKind) show?.Invoke(ticket.Ask.Session, why);
    }

    // The list retains ask order for ties. Recompute the counts after each grant.
    IEnumerable<Ticket> Order()
    {
        var repositories = held.Keys.CountBy(t => t.Ask.Repository).ToDictionary();
        var sessions = held.Keys.CountBy(t => t.Ask.Session).ToDictionary();
        return waiting.OrderBy(t => repositories.GetValueOrDefault(t.Ask.Repository))
            .ThenBy(t => sessions.GetValueOrDefault(t.Ask.Session));
    }

    public async Task LookAsync(HalClient hal, DateTimeOffset deadline, CancellationToken until)
    {
        // A release with nobody in line needs no Hal call. In particular it cannot
        // share a failed record batch with the releasing session's next prepare.
        if (!Waiting) return;
        var reading = (await hal.LoadAsync(deadline, until).ConfigureAwait(false)).Value;
        if (reading is not null && (previous is null || reading.ProcessorTime > previous.ProcessorTime))
        {
            idle = reading.Processors;
            if (previous is not null)
            {
                var elapsed = reading.ProcessorTime - previous.ProcessorTime;
                idle *= Math.Clamp(1 - (reading.ProcessorBusy - previous.ProcessorBusy) / elapsed, 0, 1);
            }
            previous = reading;
            fresh.Clear();
        }
        double memory = reading?.MemoryAvailable ?? long.MaxValue;
        var processors = reading is null ? double.MaxValue : idle - fresh.Sum(t => held[t].Processors);
        foreach (var (ticket, cost) in held)
        {
            long current = 0;
            foreach (var group in ticket.Running())
                current += (await hal.MeasureAsync(group, deadline, until).ConfigureAwait(false)).Value?.Memory ?? 0;
            memory -= Math.Max(0, cost.Memory - current);
        }

        var grants = new List<(Ticket Ticket, Grant Grant)>();
        while (Waiting)
        {
            var ahead = held.Keys.Select(t => t.Ask.Session).ToList();
            Ticket? winner = null;
            foreach (var ticket in Order())
            {
                if (ticket.Ended) continue;
                var ask = ticket.Ask;
                var cost = costs.Estimate(ask);
                var shortMemory = memory < cost.Memory;
                var shortCpu = processors < cost.Processors;
                var squeezed = shortMemory || shortCpu;
                if (squeezed && held.Keys.Any(t => t.Ask.Kind == ask.Kind)
                    && !(ask.Span is { } span && clock.GetElapsedTime(ticket.Since) >= span))
                {
                    Explain(ticket, new(shortMemory ? "memory" : "processors",
                        Math.Max(0, shortMemory ? memory : processors), shortMemory ? cost.Memory : cost.Processors,
                        string.Join(", ", ahead.Distinct())));
                    ahead.Add(ask.Session);
                    continue;
                }
                var factor = !shortCpu ? 1 : processors <= 0 ? 3 : Math.Min(3, cost.Processors / processors);
                winner = ticket;
                grants.Add((ticket, new(squeezed, ask.Span * factor)));
                held.Add(ticket, cost);
                fresh.Add(ticket);
                memory -= cost.Memory;
                processors -= cost.Processors;
                break;
            }
            if (winner is null) break;
            waiting.Remove(winner);
            Explain(winner, null);
        }
        foreach (var (ticket, grant) in grants) ticket.Give(grant);
    }
}
