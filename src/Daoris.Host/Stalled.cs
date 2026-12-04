using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Kind `stalled`: one row for each subject a subscriber of the bus has stalled at (its handler threw, or overran its bound), with why and
/// since when, read from <see cref="Bus.Stalled"/> each time it changes. A subject delivered again leaves the rows; one stalled again at another moment is a
/// change. It offers no act: the bus tries the subject again on its own timer.</summary>
sealed class StalledRows : IRowSource
{
    readonly RowFeed feed;

    public StalledRows(Bus bus, IClock clock)
    {
        feed = new(clock.Now.ToUnixTimeMilliseconds(), () => [.. bus.Stalled.Select(p => new Row($"stalled/{p.Subscriber}/{p.Subject}", "stalled", 0, Text.Written(p.Subject),
            Text.Written(p.Why), RowState.Failed, Text.Of("host.waits.stalled", new Dictionary<string, string> { ["subscriber"] = p.Subscriber }), p.Since, null, [],
            new Evidence("measured", p.Since, null), [], Subject: p.Subject))]);
        bus.StalledChanged += feed.Refresh;
    }

    public string Kind => "stalled";

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct) => Task.FromResult(new Answer(null, new Words("host.refused.stalled")));
}
