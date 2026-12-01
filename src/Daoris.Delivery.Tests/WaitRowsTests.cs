using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>What a run that waits for its line's landing tells an ask's page: the quest it waits for, read from the lease queue.</summary>
public class WaitRowsTests
{
    [Fact]
    public void A_run_queued_for_the_landing_lease_names_the_quest_that_holds_it_and_one_that_holds_it_or_is_not_queued_names_none()
    {
        var t = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
        var run = RunState.Of([(t, new Taken("r", "quest-b", "work", "main", "c1", "p"))]);
        var waiting = new Waiting(Step.Land, "lease", t.AddMinutes(2), null, null);
        var held = new LeaseView("run-a", "quest-a", t.AddMinutes(1), 0);

        var row = DeliveryRows.Wait("run-b", run, waiting, held, 2)!;

        Assert.Equal(("run-b/wait", "wait", "quest-b", "quest-a", RowState.Waiting, "read", t.AddMinutes(2)), (row.Id, row.Kind, row.Subject, row.Class, row.State, row.Evidence.How, row.Since));
        Assert.Null(DeliveryRows.Wait("run-a", run, waiting, held, 0));
        Assert.Null(DeliveryRows.Wait("run-b", run, waiting, null, 2));
    }
}
