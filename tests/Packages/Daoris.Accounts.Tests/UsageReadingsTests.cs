using Daoris.Runtime;
using Xunit;

namespace Daoris.Accounts.Tests;

public sealed class UsageReadingsTests
{
    static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    static AccountPhase After(AccountReadings account, double minutes) => account.PhaseAt(AccountPhase.SignedIn, At.AddMinutes(minutes));

    [Fact]
    public void A_full_window_with_no_reset_holds_the_account_until_it_would_be_tried_and_each_reading_counts_from_its_own_time()
    {
        var account = new AccountReadings();
        account.Record(new("rejected", Window: "week", Blocks: true), At);
        Assert.Equal([AccountPhase.Limited, AccountPhase.SignedIn], new[] { 14.9, 15 }.Select(m => After(account, m)));
        account.Record(new("rejected", Window: "week", Blocks: true), At.AddMinutes(10));
        Assert.Equal([AccountPhase.Limited, AccountPhase.SignedIn], new[] { 24.9, 25 }.Select(m => After(account, m)));
    }

    [Fact]
    public void A_turn_stopped_with_no_reset_holds_the_account_until_it_would_be_tried()
    {
        var account = new AccountReadings();
        account.Ended(new(At, null), At);
        Assert.Equal([AccountPhase.Limited, AccountPhase.SignedIn], new[] { 14.9, 15 }.Select(m => After(account, m)));
    }

    [Fact]
    public void A_reset_the_provider_named_still_ends_a_full_window()
    {
        var account = new AccountReadings();
        account.Record(new("rejected", At.AddHours(3), Window: "week", Blocks: true), At);
        Assert.Equal([AccountPhase.Limited, AccountPhase.SignedIn], new[] { 179.9, 180 }.Select(m => After(account, m)));
    }
}
