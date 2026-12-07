using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Kind `stalled`: one row for each subject a subscriber of the bus has stalled at (its handler threw, or overran its bound), with why and
/// since when, read from <see cref="Bus.Stalled"/> each time it changes. A subject delivered again leaves the rows; one stalled again at another moment is a
/// change. It offers no act: the bus tries the subject again on its own timer.</summary>
sealed class StalledRows : IRowSource
{
    readonly RowFeed feed;

    public StalledRows(Bus bus, TimeProvider clock)
    {
        feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds(), () => [.. bus.Stalled.Select(Describe)]);
        bus.StalledChanged += feed.Refresh;
    }

    /// <summary>A subject stalled is a step Daoris tries again: the subscriber is a unit's name and the why an exception's English, so the title and the wait say it in words, and the detail
    /// alone names what stalled and why, which tells two stalled rows apart.</summary>
    internal static Row Describe(StalledSubject p) => new($"stalled/{p.Subscriber}/{p.Subject}", "stalled", 0, Text.Of("host.stalled"), Text.Written($"{p.Subject}: {p.Why}"), RowState.Failed, Text.Of("host.waits.stalled"), p.Since, null, [],
        new Evidence("measured", p.Since, null), [], Subject: p.Subject);

    public string Kind => "stalled";

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct) => Task.FromResult(new Answer(null, new Words("host.refused.stalled")));
}
