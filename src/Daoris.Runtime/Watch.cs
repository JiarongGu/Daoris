using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    const string CardsWatch = "runtime.cards", GuidanceWatch = "runtime.guidance";
    // A program that only waits still turns its event loop now and then. Work takes far more of a processor than this share.
    const double AtWork = 0.02;
    readonly OpenCards cards = new();
    readonly Guidance guidance = new();

    (Session Session, DateTimeOffset From)[] Owing()
    {
        lock (gate)
            return [.. from s in table.Sessions.Values
                       let owed = Standing.Owed(s, cards)
                       where owed is not null
                       select (s, owed.Value)];
    }

    /// <summary>One loop over the whole table, so no path of a session has to start or stop a timer of its own (note 77).
    /// A silence goes on record once. The runtime ends, moves and restarts nothing for it (D45).</summary>
    async Task WatchAsync(CancellationToken until)
    {
        // No one listened before now, so no silence counts from earlier.
        var awake = clock.GetUtcNow();
        // The sessions looked at and left for now, each until it speaks or its time comes.
        var left = new Dictionary<string, (long After, DateTimeOffset Until)>();

        DateTimeOffset Counted(DateTimeOffset from) => from > awake ? from : awake;
        DateTimeOffset Due((Session Session, DateTimeOffset From) owing) =>
            left.TryGetValue(owing.Session.Id, out var look) && look.After == owing.Session.Vitals.Seq && look.Until > awake
                ? look.Until : Counted(owing.From) + policy.Silence;

        // A timer stands still while the machine sleeps and the clock goes on. Such a gap is nobody's silence.
        async Task<bool> PassAsync(DateTimeOffset at)
        {
            var now = clock.GetUtcNow();
            if (at <= now) return true;
            await Task.Delay(at - now, clock, until).ConfigureAwait(false);
            now = clock.GetUtcNow();
            if (now - at <= policy.Look) return true;
            awake = now;
            return false;
        }

        while (true)
        {
            // A silence that starts while this waits is due no sooner than the next pass.
            if (!await PassAsync(Owing().Select(Due).Append(clock.GetUtcNow() + policy.Silence).Min()).ConfigureAwait(false)) continue;

            var silent = Owing().Where(o => Due(o) <= clock.GetUtcNow()).ToArray();
            string[] groups = [.. silent.SelectMany(o => Groups(o.Session))];
            var before = await LoadAsync(groups, until).ConfigureAwait(false);
            if (before is not null && !await PassAsync(clock.GetUtcNow() + policy.Look).ConfigureAwait(false)) continue;
            LoadSpan? span = before is not null && await LoadAsync(groups, until).ConfigureAwait(false) is { } after ? new(before, after) : null;
            foreach (var (session, from) in silent)
            {
                // It spoke while its programs were looked at.
                if (Table()[session.Id].Vitals.Seq != session.Vitals.Seq) continue;
                var (programs, busy) = Look(session, span);
                var now = clock.GetUtcNow();
                var working = busy == true && now - Counted(from) < policy.SilenceAtWork;
                left[session.Id] = (session.Vitals.Seq, now + (working ? policy.Silence : policy.Look));
                if (working) continue;
                var silence = new SessionFact.Silent(session.Id, from, session.Vitals.Seq) { Programs = programs, Busy = busy };
                try { await WriteAsync(new([silence], []), until: until).ConfigureAwait(false); }
                // One refused or expired write must not end the watch. The session stays due and is tried again after the next look.
                catch (Exception) when (!until.IsCancellationRequested) { }
            }
        }
    }

    static IEnumerable<string> Groups(Session s) => s.Launches.Select(l => l.Fact.Launch);

    /// <summary>What the groups have used so far. None where there is nothing to look at or Hal cannot say.</summary>
    async Task<MachineReading?> LoadAsync(string[] groups, CancellationToken until)
    {
        if (groups.Length == 0) return null;
        try
        {
            return (await new HalClient(handle).LoadAsync(groups, writes.Deadline, until).ConfigureAwait(false)).Value;
        }
        catch (Exception) when (!until.IsCancellationRequested) { return null; }
    }

    // Programs whose use Hal cannot see all of may be at work even where the rest rests. That is unknown, not idle.
    static (int? Programs, bool? Busy) Look(Session s, LoadSpan? span)
    {
        if (span is not { } read) return (null, null);
        string[] groups = [.. Groups(s).Where(g => read.From.Groups.ContainsKey(g) && read.To.Groups.ContainsKey(g))];
        if (groups.Length == 0) return (null, null);
        var busy = groups.Sum(read.Processors) >= AtWork;
        return (groups.Sum(g => read.To.Groups[g].Processes), busy || !groups.Any(g => read.To.Groups[g].Partial) ? busy : null);
    }
}
