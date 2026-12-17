using Daoris.Hal.Protocol;

namespace Daoris.Admission;

public sealed record PlaceReading(string Kind, string Key, string Repository, string Session, Cost Estimate, Cost? Reserved,
    IReadOnlyList<string> Groups, RoomWait? Wait, bool Squeezed);
public sealed record LoadReading(DateTimeOffset At, long Total, long Available, int Processors, double Idle,
    IReadOnlyList<PlaceReading> Places, IReadOnlyList<ProgramReading> Programs)
{
    public Cost Headroom => new(Math.Max(0, Available - Places.Sum(p => p.Reserved?.Memory ?? 0)),
        Math.Max(0, Idle - Places.Sum(p => p.Reserved?.Processors ?? 0)));
}

sealed class Headroom(Costs costs, TimeProvider clock, Action<string, RoomWait?>? show)
{
    readonly long began = clock.GetTimestamp();
    readonly List<Ticket> tickets = [];
    Reading? previous;
    public IEnumerable<Ticket> All => tickets;
    public void Add(Ticket ticket) => tickets.Add(ticket);
    public void Remove(Ticket ticket)
    {
        tickets.Remove(ticket);
        ticket.Retire();
        Explain(ticket, null);
    }

    void Explain(Ticket ticket, RoomWait? why)
    {
        if (ticket.Wait == why) return;
        ticket.Waiting(why);
        if (ticket.Ask.Kind == Demand.SessionKind) show?.Invoke(ticket.Ask.Session, why);
    }

    public TimeSpan Now => clock.GetElapsedTime(began);
    public TimeSpan? Next(TimeSpan judged)
    {
        var beat = judged + AdmissionService.Beat;
        return tickets.Where(t => t.Estimate is null && !t.Ended)
            .Min(t => (TimeSpan?)(t.Due > judged && t.Due < beat ? t.Due : beat));
    }

    // Refresh bytes on every look. Machine and group rates move together, at most once a beat.
    sealed record Reading(MachineReading Baseline, long Memory, double Idle, Dictionary<string, Cost> Live)
    {
        public static Reading? From(MachineReading? m, Reading? last)
        {
            if (m is null) return null;
            var before = last?.Baseline ?? m;
            var elapsed = m.ProcessorTime - before.ProcessorTime;
            var advance = m.SampledAt - before.SampledAt >= AdmissionService.Beat && elapsed > TimeSpan.Zero;
            var idle = !advance ? last?.Idle ?? m.Processors
                : m.Processors * Math.Clamp(1 - (m.ProcessorBusy - before.ProcessorBusy) / elapsed, 0, 1);
            double Rate(string name, GroupUsage usage) => !advance ? last?.Live.GetValueOrDefault(name)?.Processors ?? 0
                : (usage.Processor - (before.Groups.GetValueOrDefault(name)?.Processor ?? default)) / elapsed * m.Processors;
            return new(advance ? m : before, m.MemoryAvailable, idle,
                m.Groups.ToDictionary(g => g.Key, g => new Cost(g.Value.Memory, Rate(g.Key, g.Value))));
        }
    }

    // Null groups means waiting. An idle holder has an empty set and pays its whole estimate.
    sealed record Entry(Ticket Place, Cost Cost, string[]? Groups)
    {
        public Demand Ask => Place.Ask;

        public Cost Reservation(Reading reading)
        {
            var live = Groups!.Select(g => reading.Live.GetValueOrDefault(g)).OfType<Cost>().ToArray();
            return new(Math.Max(0, Cost.Memory - live.Sum(g => g.Memory)),
                Math.Max(0, Cost.Processors - live.Sum(g => g.Processors)));
        }
    }

    sealed record Decision(Entry Entry, Grant? Grant, RoomWait? Wait);

    static List<Decision> Judge(Reading? reading, Entry[] tickets, TimeSpan now)
    {
        var held = tickets.Where(t => t.Groups is not null).ToList();
        var waiting = tickets.Where(t => t.Groups is null).ToList();
        double memory = double.PositiveInfinity, processors = double.PositiveInfinity;
        if (reading is not null)
        {
            memory = reading.Memory;
            processors = reading.Idle;
            foreach (var t in held)
            {
                var reserved = t.Reservation(reading);
                memory -= reserved.Memory;
                processors -= reserved.Processors;
            }
        }

        var decisions = new List<Decision>();
        while (waiting.Count > 0)
        {
            // Cut only the session queue in ask order. Rank both families together after every grant.
            var barrier = waiting.FindIndex(t => t.Ask.Kind == Demand.SessionKind && t.Place.Due <= now);
            bool Blocked(Entry t, int index) => barrier >= 0 && index > barrier && t.Ask.Kind == Demand.SessionKind;
            var repositories = held.CountBy(t => t.Ask.Repository).ToDictionary();
            var sessions = held.CountBy(t => t.Ask.Session).ToDictionary();
            var order = waiting.Where((t, index) => !Blocked(t, index))
                .OrderBy(t => repositories.GetValueOrDefault(t.Ask.Repository))
                .ThenBy(t => sessions.GetValueOrDefault(t.Ask.Session)).ToArray();
            bool Fits(Entry t) => memory >= t.Cost.Memory && processors >= t.Cost.Processors;
            var winner = order.FirstOrDefault(t => Fits(t) || !held.Any(h => h.Ask.Kind == t.Ask.Kind)
                || t.Ask.Kind == Demand.ProgramKind && t.Place.Due <= now);
            if (winner is null)
            {
                var ahead = held.Select(t => t.Ask.Session).ToList();
                foreach (var (position, t) in order.Concat(waiting.Where(Blocked)).Index())
                {
                    if (t.Ask.NoWait) continue;
                    // Behind a barrier the missing room is the older session's.
                    var cost = position < order.Length ? t.Cost : waiting[barrier].Cost;
                    var behind = string.Join(", ", ahead.Distinct());
                    var wait = memory < cost.Memory
                        ? new RoomWait("memory", Math.Max(0, memory), cost.Memory, behind)
                        : new RoomWait("processors", Math.Max(0, processors), cost.Processors, behind);
                    decisions.Add(new(t, null, wait));
                    ahead.Add(t.Ask.Session);
                }
                break;
            }
            var need = winner.Cost;
            var factor = processors >= need.Processors ? 1 : processors <= 0 ? 3 : Math.Min(3, need.Processors / processors);
            decisions.Add(new(winner, new(!Fits(winner), winner.Ask.Kind == Demand.ProgramKind ? winner.Ask.Span * factor : null), null));
            waiting.Remove(winner);
            held.Add(winner);
            memory -= need.Memory;
            processors -= need.Processors;
        }
        return decisions;
    }

    Entry[] Entries() => [.. tickets.Where(t => !t.Ended)
        .Select(t => new Entry(t, t.Estimate ?? costs.Estimate(t.Ask), t.Estimate is null ? null : t.Running()))];

    async Task<MachineReading?> SampleAsync(Entry[] entries, HalClient hal, DateTimeOffset deadline, CancellationToken until)
    {
        var result = await hal.LoadAsync(entries.SelectMany(t => t.Groups ?? []), deadline, until).ConfigureAwait(false);
        if (!result.Done) throw new HalFault(result.Fault!.Value, result.Reason);
        previous = Reading.From(result.Value, previous);
        return result.Value;
    }

    // Share the rate baseline and the reservation calculation. Inspection never judges a ticket.
    public async Task<LoadReading?> InspectAsync(HalClient hal, DateTimeOffset deadline, CancellationToken until)
    {
        var entries = Entries();
        var sample = await SampleAsync(entries, hal, deadline, until).ConfigureAwait(false);
        if (sample is null || previous is not { } reading) return null;
        PlaceReading Describe(Entry e) => new(e.Ask.Kind, e.Ask.Key, e.Ask.Repository, e.Ask.Session, e.Cost,
            e.Groups is null ? null : e.Reservation(reading), e.Groups ?? [], e.Place.Wait,
            e.Place.Granted.IsCompletedSuccessfully && e.Place.Granted.Result.Squeezed);
        return new(clock.GetUtcNow(), sample.MemoryTotal, sample.MemoryAvailable, sample.Processors, reading.Idle,
            [.. entries.Where(e => !e.Place.Ended).Select(Describe)], sample.Programs);
    }

    public async Task<TimeSpan> LookAsync(HalClient hal, DateTimeOffset deadline, CancellationToken until)
    {
        // A release with nobody waiting must not put a load in the next prepare's write batch.
        if (tickets.All(t => t.Estimate is not null || t.Ended)) return Now;
        var entries = Entries();
        await SampleAsync(entries, hal, deadline, until).ConfigureAwait(false);
        var looked = Now;
        var decisions = Judge(previous, [.. entries.Where(t => !t.Place.Ended)], looked);
        foreach (var d in decisions) Explain(d.Entry.Place, d.Wait);
        foreach (var d in decisions)
            if (d.Grant is { } grant) d.Entry.Place.Give(d.Entry.Cost, grant);
        return looked;
    }
}
