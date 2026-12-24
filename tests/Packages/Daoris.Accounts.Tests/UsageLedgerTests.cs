using Daoris.Runtime;

namespace Daoris.Accounts.Tests;

public sealed class UsageLedgerTests
{
    static readonly DateTimeOffset noon = new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_turn_counts_once_with_its_last_totals_and_what_nobody_told_stays_unknown()
    {
        var ledger = new UsageLedger();
        var scope = new UsageScope(new("maker", "day", "u1"), "daoris", "builder", "small");
        ledger.Report("a", 1, 1, new(0, 10, 1), noon);
        ledger.Report("a", 1, 1, new(0, 30, 4), noon.AddMinutes(1));

        var key = ledger.Ended("a", 1, 1, noon.AddMinutes(2), scope, "day");
        // The next turn told nothing, another conversation told only what it read, and a report of an earlier run is not this one's.
        ledger.Ended("a", 1, 2, noon.AddMinutes(3), scope, "day");
        ledger.Report("b", 1, 1, new(0, 5, null), noon);
        ledger.Ended("b", 1, 1, noon.AddMinutes(4), scope, "renamed");
        ledger.Report("c", 1, 1, new(0, 100, 100), noon);
        ledger.Ended("c", 2, 1, noon.AddMinutes(5), scope, "renamed");
        ledger.Ended("a", 1, 3, noon.AddDays(1), scope with { Repository = "other" }, "day");

        Assert.Equal(2, ledger.Days.Count);
        var day = ledger.Days[key];
        Assert.Equal(("2026-01-02", "renamed", 35L, 4L), (day.Day, day.Account, day.Input, day.Output));
        Assert.Equal([30L, null, 5L, null], day.Readings.Select(r => r.Input));
        Assert.Null(ledger.Days.Values.Single(d => d.Repository == "other").Input);
    }
}
