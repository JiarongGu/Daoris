using System.Globalization;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Kind `machine`: the scheduler's own account of the machine (docs/rebuild/30-scheduler.md) as rows, read each time it changes. `machine` is the panel (its counts, `Waiting` while any work waits), `machine/reading` the reading it judged on, and a row a piece of work
/// (a session, a check, a copy): what waits first, each with the scheduler's reason and the bound it starts anyway at, then what runs that the board does not show (a check, a copy); a running
/// session stands on the board, so the panel counts it and lists it not. The work of a session opens its page. It offers no act.</summary>
sealed class MachineRows : IRowSource
{
    const long Gb = 1L << 30;

    readonly RowFeed feed;

    public MachineRows(Scheduler scheduler, IClock clock, Func<string, string?> titleOf)
    {
        feed = new(clock.Now.ToUnixTimeMilliseconds(), () => { var (items, reading) = scheduler.Items(); return [.. Describe(items, reading, clock.Now, titleOf)]; });
        scheduler.Changed += feed.Refresh;
    }

    public string Kind => "machine";

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct) => Task.FromResult(new Answer(null, new Words("host.refused.machine")));

    static string One(double value) => value.ToString("F1", CultureInfo.InvariantCulture);

    /// <summary>`titleOf` says a session by its title (its ask is named for its role and agent, which says nothing to the reader).</summary>
    internal static IEnumerable<Row> Describe(IReadOnlyList<Listed> items, Reading reading, DateTimeOffset now, Func<string, string?>? titleOf = null)
    {
        var taken = new HashSet<string>();
        string Id(Listed i)
        {
            var id = $"machine/{i.Kind}/{i.Holder}";
            return taken.Add(id) ? id : $"{id}/{taken.Count}";
        }
        var evidence = new Evidence("measured", reading.At ?? now, null);
        var rows = items.Where(i => i.Waiting || i.Kind != Ask.Session).OrderByDescending(i => i.Waiting).Select(i => new Row(Id(i), "admitted", 1, Text.Written(i.Kind == Ask.Session && titleOf?.Invoke(i.Holder) is { } title ? title : i.Name),
            new Text(new Words(i.Repo.Length == 0 ? "machine.kind." + i.Kind : "machine.detail", new Dictionary<string, string> { ["repo"] = i.Repo }, new Dictionary<string, Words> { ["kind"] = new("machine.kind." + i.Kind) }), null),
            i.Waiting ? RowState.Waiting : RowState.Working, i.Why is null ? null : new Text(new Words("machine.waits", null, new Dictionary<string, Words> { ["why"] = i.Why }, i.Until is { } at ? new Dictionary<string, DateTimeOffset> { ["until"] = at } : null), null),
            i.Since, i.Until, [], new Evidence("measured", i.Since, null), [], Shape.Entry, null, i.Kind == Ask.Copy ? null : $"session/{i.Holder}", null, "fold")).ToList();
        var (running, waiting) = (items.Count(i => !i.Waiting), items.Count(i => i.Waiting));
        var read = reading.MemoryFree is { } free && reading.ProcessorsIdle is { } idle
            ? new Row("machine/reading", "reading", 1, Text.Of("machine.reading", new Dictionary<string, string> { ["memory"] = One(free / (double)Gb), ["idle"] = One(idle), ["all"] = reading.Processors.ToString(CultureInfo.InvariantCulture) }), null,
                RowState.Idle, null, null, null, [], evidence, [], Shape.Fact) : null;
        var counts = running + waiting == 0 ? Text.Of("machine.idle") : Text.Of("machine.counts", new Dictionary<string, string> { ["running"] = running.ToString(CultureInfo.InvariantCulture), ["waiting"] = waiting.ToString(CultureInfo.InvariantCulture) });
        var panel = new Row("machine", "machine", 1, Text.Of("host.machine"), counts, waiting > 0 ? RowState.Waiting : running > 0 ? RowState.Working : RowState.Idle, null, null, null, [], evidence,
            [.. read is null ? [] : new[] { read.Id }, .. rows.Select(r => r.Id)], Shape.Region) { Figures = new Dictionary<string, long> { ["running"] = running, ["waiting"] = waiting } };
        return [panel, .. read is null ? [] : new[] { read }, .. rows];
    }
}
