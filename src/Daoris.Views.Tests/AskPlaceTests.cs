using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The ask's page: the owner's words, the requirements with each quest's proof, a lane for each repository, what waits on what across the lanes, and the rail
/// reused with its Progress and Changes cards grouped by repository. Views chooses, groups and words; the units' rows carry every state.</summary>
public class AskPlaceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    static Row R(string id, string kind, int minutes = 0, RowState state = RowState.Idle, Shape shape = Shape.Line, string? subject = null, string? @class = null, Text? title = null, Text? detail = null, Text? waits = null,
        IReadOnlyDictionary<string, long>? figures = null, params string[] children) =>
        new(id, kind, 1, title ?? Text.Written(id), detail, state, waits, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), null), children, shape, subject, null, null, @class, figures);

    static Row[] Rows() =>
    [
        R("ask/a1", "ask", 0, RowState.Working, title: Text.Written("export it and say so"), detail: Text.Of("work.ask.progress"), figures: new Dictionary<string, long> { ["questions-earlier"] = 4 }, children: ["quest/q1", "quest/q2", "quest/q3"]),
        R("ask/a0", "ask", -60, RowState.Done, title: Text.Written("an older ask")),
        R("quest/q1", "quest", 1, RowState.Working, @class: "api", title: Text.Written("Add export")),
        R("quest/q2", "quest", 2, RowState.Waiting, @class: "docs", title: Text.Written("Add docs"), waits: Text.Of("work.waits.taker")),
        R("quest/q3", "quest", -10, RowState.Working, @class: "api", title: Text.Written("Add tests")),   // published last, moved first
        R("line/q1", "line", 3, RowState.Working, subject: "q1", detail: Text.Of("line.detail")),
        R("run-1", "run", 4, RowState.Waiting, Shape.Run, "q1", title: Text.Of("delivery.run.title"), detail: Text.Of("delivery.run.commit"), waits: Text.Of("delivery.waits.lease"), children: ["run-1/checks"]),
        R("run-1/checks", "requirement", 4, RowState.Done, Shape.Requirement, "q1", "check"),
        R("need/a1/0", "need", 0, RowState.Working, Shape.Need, "a1", children: ["proof/a1/0/q1", "proof/a1/0/q2"]),
        R("proof/a1/0/q1", "proof", 5, RowState.Done, subject: "q1", @class: "api"),
        R("proof/a1/0/q2", "proof", 6, RowState.Waiting, subject: "q2", @class: "docs"),
        R("run-2/wait", "wait", 7, RowState.Waiting, subject: "q2", @class: "q1"),
        R("run-3/wait", "wait", 8, RowState.Waiting, subject: "q2", @class: "q-elsewhere"),
        R("c1", "change", 5, subject: "q1", @class: "commit"),
        R("f1", "change", 5, subject: "q1", @class: "file", figures: new Dictionary<string, long> { ["added"] = 3, ["removed"] = 1 }),
        R("fact/q1/folder", "fact", subject: "q1", @class: "folder"),
    ];

    static Layout Page(params Row[] rows) => Places.Of("ask/a1", rows, Noon, Places.Tail);

    static Row Extra(Layout page, string id) => page.Extra.Single(r => r.Id == id);

    static Section Section(Layout page, string id) => page.Regions.SelectMany(r => r.Sections).Single(s => s.Id == id);

    [Fact]
    public void The_page_holds_the_owners_words_then_each_requirement_with_the_proofs_under_it_and_a_proof_opens_the_line_that_gave_it_where_there_is_one()
    {
        var page = Page(Rows());

        Assert.True(Places.Exists("ask/a1"));
        Assert.Equal(["section/ask", "section/words", "section/needs", "section/lanes", "section/waits"], page.Regions.Single(r => r.Id == "region/main").Sections.Select(s => s.Id));
        var words = Extra(page, "words/a1");
        Assert.Equal((Shape.SaidOwner, "export it and say so"), (words.Shape, words.Title.Authored));
        var earlier = Extra(page, Section(page, "section/ask").Members[^1]).Title.Words!;   // the questions about the ask no row shows, counted under its header
        Assert.Equal(("views.questions.earlier", "4"), (earlier.Key, earlier.Args!["count"]));
        Assert.Equal(["need/a1/0"], Section(page, "section/needs").Members);
        Assert.Equal(("session/q1", null), (Extra(page, "proof/a1/0/q1").Opens, Extra(page, "proof/a1/0/q2").Opens));
    }

    [Fact]
    public void A_lane_is_a_quest_under_its_repository_taking_the_lines_state_and_wait_and_showing_its_delivery_run_and_it_opens_the_session()
    {
        var page = Page(Rows());

        Assert.Equal(["lane-group/a1/api", "lane-group/a1/docs"], Section(page, "section/lanes").Members);
        var group = Extra(page, "lane-group/a1/api");
        Assert.Equal((Shape.Region, "api", "lane/q1,lane/q3"), (group.Shape, group.Title.Authored, string.Join(",", group.Children)));   // in the order the quests were published
        var lane = Extra(page, "lane/q1");
        Assert.Equal(("Add export", RowState.Working, "session/q1", "run-1", "line.detail", Noon.AddMinutes(3)), (lane.Title.Authored, lane.State, lane.Opens, string.Join(",", lane.Children), lane.Detail!.Words!.Key, lane.Since));   // the run is named, not copied; the moment is the line's
        Assert.DoesNotContain(page.Extra, r => r.Id == "lane/q1/run");
        var closed = Places.Of("ask/a1", Rows().Select(r => r.Id == "quest/q1" ? r with { State = RowState.Done } : r).ToArray(), Noon, Places.Tail);
        var over = Extra(closed, "lane/q1");   // a closed lane drops the line's detail and evidence and takes the quest's
        Assert.Equal((RowState.Done, null, null, Noon.AddMinutes(1), "session/q1"), (over.State, over.Detail, over.WaitsOn, over.Since, over.Opens));
        var bare = Extra(page, "lane/q2");   // no line yet: the quest's own state and wait, nothing to open, no run
        Assert.Equal((RowState.Waiting, "work.waits.taker", null, 0), (bare.State, bare.WaitsOn!.Words!.Key, bare.Opens, bare.Children.Count));
    }

    [Fact]
    public void What_waits_on_what_lists_a_wait_between_two_lanes_of_the_ask_with_its_evidence_and_ignores_a_wait_on_a_quest_of_another_ask()
    {
        var page = Page(Rows());

        Assert.Equal(["edge/q2"], Section(page, "section/waits").Members);
        var edge = Extra(page, "edge/q2");
        Assert.Equal(("views.ask.waits-on", "Add docs", "Add export", RowState.Waiting, "read", Noon.AddMinutes(7)), (edge.Title.Words!.Key, edge.Title.Words.Args!["lane"], edge.Title.Words.Args["on"], edge.State, edge.Evidence.How, edge.Evidence.AsOf));
        var none = Page(Rows().Where(r => r.Kind != "wait").ToArray());
        Assert.Equal("views.ask.waits.none", Section(none, "section/waits").Detail!.Words!.Key);
    }

    [Fact]
    public void An_ask_that_is_not_there_says_so_and_holds_nothing_else()
    {
        var page = Places.Of("ask/nothing", Rows(), Noon, Places.Tail);

        var main = page.Regions.Single(r => r.Id == "region/main").Sections;
        Assert.Equal(("section/ask", "views.ask.none", 1), (main[0].Id, main[0].Detail!.Words!.Key, main.Count));
    }

    [Fact]
    public void The_rail_is_reused_with_progress_and_changes_cards_for_each_repository_each_figured_from_its_own_lanes()
    {
        var rail = Page(Rows()).Regions.Single(r => r.Id == "region/rail");

        Assert.Equal(["rail/progress/api", "rail/changes/api", "rail/progress/docs", "rail/changes/docs"], rail.Sections.Select(s => s.Id));
        var progress = rail.Sections[0];
        Assert.Equal(("run-1/checks", "views.rail.progress", Shape.Requirement), (string.Join(",", progress.Members), progress.Detail!.Words!.Key, progress.Draw));
        Assert.Equal(("views.ask.rail.progress", "api"), (progress.Title, progress.Args!["repo"]));
        var changes = rail.Sections[1];
        Assert.Equal(["c1", "f1", "rail/checks/q1"], changes.Members);
        Assert.Equal(("3", "1"), (changes.Detail!.Words!.Args!["added"], changes.Detail.Words.Args["removed"]));
        Assert.Empty(rail.Sections[2].Members);
        Assert.Equal("views.rail.not-reported", rail.Sections[3].Detail!.Words!.Key);
    }

    [Fact]
    public void The_asks_are_listed_newest_first_in_the_side_of_the_list_and_of_a_page_and_each_opens_its_page()
    {
        foreach (var layout in new[] { Places.Of("asks", Rows(), Noon, Places.Tail), Page(Rows()) })
        {
            Assert.Equal(["ask/a1", "ask/a0"], layout.Regions.Single(r => r.Id == "region/side").Sections.Single(s => s.Id == "side/asks").Members);
            Assert.Equal(("ask/a1", "ask/a0"), (layout.Opens["ask/a1"], layout.Opens["ask/a0"]));
        }
    }
}
