using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The machine as the window shows it: what the scheduler admitted and what it holds back, each waiting item with the scheduler's own reason and the bound it starts anyway at, read through Host's rows.</summary>
public class MachineRowsTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    const long GB = 1L << 30;

    [Fact]
    public void A_waiting_item_says_the_schedulers_reason_and_its_bound_a_running_check_where_it_runs_a_running_session_stands_only_in_the_count_and_the_panel_names_the_reading()
    {
        var why = new Words(MachineWords.WaitsMemory, new Dictionary<string, string> { ["free"] = "2.0", ["need"] = "4.0" });
        var bound = Noon.AddMinutes(20);
        var items = new[]
        {
            new Listed(Ask.Session, "s1", "Add dark mode", "atlas", Noon.AddMinutes(-5), false, null, null),
            new Listed(Ask.Check, "s1", "unit", "atlas", Noon.AddMinutes(-2), false, null, null),
            new Listed(Ask.Session, "s2", "Bump the parser", "inkwell", Noon.AddMinutes(-1), true, why, bound),
        };

        var rows = MachineRows.Describe(items, new Reading(11 * GB, 5, 16, Noon), Noon).ToDictionary(r => r.Id);

        var panel = rows["machine"];
        Assert.Equal(("machine", RowState.Waiting, 2L, 1L), (panel.Kind, panel.State, panel.Figures!["running"], panel.Figures["waiting"]));
        Assert.Equal(["machine/reading", "machine/session/s2", "machine/check/s1"], panel.Children);   // the reading, what waits, then what runs that the board does not show
        Assert.False(rows.ContainsKey("machine/session/s1"));   // a running session is on the board: the panel counts it and lists it not
        var waiting = rows["machine/session/s2"];
        Assert.Equal((Shape.Entry, RowState.Waiting, "Bump the parser", "session/s2", bound), (waiting.Shape, waiting.State, waiting.Title.Authored, waiting.Opens, waiting.Deadline));
        Assert.Equal((MachineWords.WaitsMemory, null), (waiting.WaitsOn!.Words!.Parts!["why"].Key, waiting.WaitsOn.Words.Times));   // why it waits; when it starts anyway is the row's Deadline, which the page draws once
        Assert.Equal((RowState.Working, null), (rows["machine/check/s1"].State, rows["machine/check/s1"].WaitsOn));
        Assert.Equal(("11.0", "5.0", "16"), (rows["machine/reading"].Title.Words!.Args!["memory"], rows["machine/reading"].Title.Words!.Args!["idle"], rows["machine/reading"].Title.Words!.Args!["all"]));
    }
}
