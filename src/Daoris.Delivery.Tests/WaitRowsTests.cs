using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>What a session that waits for its line's landing tells an ask's page: the session of the session ahead of it in the lease queue, from the moment it queues.</summary>
public class WaitRowsTests
{
    [Fact]
    public async Task A_landing_queued_for_its_lines_landing_has_a_wait_row_naming_the_session_of_the_landing_ahead_once_it_is_queued_and_it_is_gone_when_the_landing_lands()
    {
        using var rig = new Rig();
        var ahead = await rig.Build("ahead", "a.txt", "1\n");
        var behind = await rig.Build("behind", "b.txt", "2\n");
        await rig.Delivery.LandAsync(behind.Run, Rig.Id, behind.Commit, Bound);
        rig.Log(ahead.Run).Append(new Land("r", "main"));   // the landing of the session ahead, as its first candidate opens it
        var holder = await rig.Leases.TakeAsync("land.r.main", 1, ahead.Run.Value, "landing", "other", Bound);   // the session ahead holds the line
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var changes = rig.Delivery.Rows.Watch(stop.Token).GetAsyncEnumerator();

        var looking = rig.Delivery.LookAsync(Bound);
        Row? wait = null;
        while (wait is null && await changes.MoveNextAsync()) wait = (changes.Current as Upserted)?.Row is { Kind: "wait" } row ? row : null;

        Assert.Equal(("behind", "ahead", RowState.Waiting), (wait!.Subject, wait.Class, wait.State));
        await holder.DisposeAsync();
        await looking;
        var gone = false;
        while (!gone && await changes.MoveNextAsync()) gone = changes.Current is Removed r && r.Id == wait.Id;
        Assert.True(gone);
    }

    static CancellationToken Bound => Rig.Bound;
}
