using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The panes of the right panel: which rows of the place each holds and in what order, the figures and dots they carry, and an empty pane told apart from one nothing reports on.</summary>
public class RailCardsTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row R(string id, string kind, int minutes = 0, RowState state = RowState.Idle, Shape shape = Shape.Inline, string? subject = "q1", string? @class = null, Text? detail = null, IReadOnlyDictionary<string, long>? figures = null, params string[] children) =>
        new(id, kind, 1, Text.Written(id), detail, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), null), children, shape, subject, null, null, @class, figures);

    static Dictionary<string, long> Counts(int added, int removed) => new() { ["added"] = added, ["removed"] = removed };

    static Row SessionRow(params string[] parts) => R("line/q1", "line", 0, RowState.Working, children: parts);

    static Layout Of(string place, IEnumerable<Row> rows) => Places.Of(place, [.. rows], Noon, Places.Tail, Noon.AddMinutes(30));

    static IReadOnlyList<Section> Panes(Layout layout) => layout.Regions.Single(r => r.Id == "region/rail").Sections;

    static Section Pane(IEnumerable<Row> rows, string name, string place = "session/q1") => Panes(Of(place, rows)).Single(s => s.Id == $"pane/{name}");

    static string Arg(Text? text, string name) => text!.Words!.Args![name];

    [Fact]
    public void A_session_has_four_panes_and_a_main_session_two_and_home_two_each_of_class_pane_and_settings_none()
    {
        var main = R("line/m", "line", subject: "m", @class: "main");
        var machine = R("machine", "machine", shape: Shape.Region, subject: null);

        Assert.Equal(["pane/changes", "pane/checks", "pane/agents", "pane/decisions"], Panes(Of("session/q1", [SessionRow()])).Select(s => s.Id));
        Assert.Equal(["pane/sessions", "pane/decisions"], Panes(Of("session/m", [main])).Select(s => s.Id));
        Assert.Equal(["pane/machine", "pane/usage"], Panes(Of("home", [machine])).Select(s => s.Id));
        Assert.All(new[] { "session/q1", "session/m", "home" }, p => Assert.All(Panes(Of(p, [SessionRow(), main, machine])), s => Assert.Equal("pane", s.Class)));
        Assert.All(new[] { "settings", "repository/orchard" }, p => Assert.DoesNotContain(Of(p, [SessionRow()]).Regions, r => r.Id == "region/rail"));   // Settings and a set-up have no panel
        Assert.Empty(Of("home", [machine]).Regions.Single(r => r.Id == Places.Main).Own);   // the machine stands in its pane, not beside the list
    }

    [Fact]
    public void The_changes_pane_holds_the_copy_s_folder_then_the_commits_and_files_states_the_counts_and_where_the_line_landed_and_says_when_nothing_changed()
    {
        var rows = new[]
        {
            SessionRow(), R("r/k-1/folder", "fact", @class: "folder"), R("r/k-1/commit/b", "change", 6, @class: "commit"), R("r/k-1/commit/a", "change", 5, @class: "commit"),
            R("r/k-1/file/2", "change", 0, @class: "file", figures: Counts(10, 2)), R("r/k-1/file/1", "change", 0, @class: "file", figures: Counts(3, 0)),
            R("fact/q1/landed", "fact", @class: "landed"), R("fact/q1/repo", "fact", @class: "repo"),
        };

        var pane = Pane(rows, "changes");

        Assert.Equal(["r/k-1/folder", "r/k-1/commit/a", "r/k-1/commit/b", "r/k-1/file/1", "r/k-1/file/2", "fact/q1/landed"], pane.Members);   // the repository and the access go to the bar's cast line
        Assert.Equal(("views.rail.changes", "13", "2"), (pane.Detail!.Words!.Key, Arg(pane.Detail, "added"), Arg(pane.Detail, "removed")));
        Assert.Equal("views.pane.changes.none", Pane([SessionRow(), R("r/k-1/folder", "fact", @class: "folder")], "changes").Detail!.Words!.Key);   // a copy is held and nothing differs
        Assert.Equal("views.rail.not-reported", Pane([SessionRow()], "changes").Detail!.Words!.Key);
        Assert.Equal("views.rail.changes.landing", Pane([SessionRow(), R("fact/q1/landed", "fact", @class: "landed")], "changes").Detail!.Words!.Key);   // landed, its copy not yet returned
        Assert.Equal("views.rail.changes.landing", Pane([SessionRow(), R("r/k-1/folder", "fact", @class: "folder"), R("fact/q1/landed", "fact", @class: "landed")], "changes").Detail!.Words!.Key);   // landed with its copy still held: its diff is empty, and "nothing changed" would be false
    }

    [Fact]
    public void The_checks_pane_is_the_requirements_of_the_sessions_run_in_the_run_order_and_says_it_waits_for_a_landing_apart_from_a_landing_that_has_none()
    {
        var rows = new[]
        {
            SessionRow(), R("landing-1", "landing", 1, RowState.Working, Shape.Landing, children: ["landing-1/reader", "landing-1/checks"]),
            R("landing-1/checks", "requirement", 2, RowState.Done, Shape.Requirement, @class: "check"), R("landing-1/reader", "requirement", 3, RowState.Working, Shape.Requirement, @class: "reader"),
            R("landing-9/checks", "requirement", 3, RowState.Done, Shape.Requirement, "q2"),
        };

        var pane = Pane(rows, "checks");

        Assert.Equal(["landing-1/reader", "landing-1/checks"], pane.Members);
        Assert.Equal(("views.rail.progress", "1", "2", RowState.Working), (pane.Detail!.Words!.Key, Arg(pane.Detail, "done"), Arg(pane.Detail, "total"), pane.State));
        Assert.Equal("views.pane.checks.waiting", Pane([SessionRow()], "checks").Detail!.Words!.Key);   // no landing yet: what it will check is not known
        Assert.Equal("views.pane.checks.none", Pane([SessionRow(), R("landing-2", "landing", 1, RowState.Working, Shape.Landing)], "checks").Detail!.Words!.Key);
    }

    [Fact]
    public void The_agents_pane_holds_each_start_then_the_readers_the_holders_and_the_processes_oldest_first_then_the_accounts_and_counts_no_work_it_does_not_have()
    {
        var rows = new[]
        {
            SessionRow("part/q1/1"), R("part/q1/1", "part", 1, RowState.Working, Shape.Agent),
            R("landing-1/reader/agent", "reader", 5, RowState.Working, Shape.Agent), R("holder/x", "holder", 3, RowState.Working, Shape.Agent),
            R("landing-1/checks/process", "process", 4, RowState.Working, Shape.Agent), R("holder/other", "holder", 2, RowState.Working, Shape.Agent, "q2"),
            R("fact/q1/account/a", "fact", 1, @class: "account", children: "a"), R("a", "account", shape: Shape.Account, subject: null, children: "a/window/five_hour"), R("a/window/five_hour", "window", subject: "a"),
        };

        var pane = Pane(rows, "agents");

        Assert.Equal(["part/q1/1", "holder/x", "landing-1/checks/process", "landing-1/reader/agent", "fact/q1/account/a"], pane.Members);
        Assert.Equal(["a/window/five_hour"], Of("session/q1", rows).Extra.Single(r => r.Id == "fact/q1/account/a").Children);   // the account's windows open under it, not the account's own card
        Assert.Equal((RowState.Working, "views.rail.working", "4"), (pane.State, pane.Detail!.Words!.Key, Arg(pane.Detail, "count")));
        Assert.Null(Pane([SessionRow("part/q1/1"), R("part/q1/1", "part", 1, RowState.Done, Shape.Agent)], "agents").Detail);   // nothing at work: no "0 at work"
        Assert.Equal(RowState.NeedsYou, Pane([.. rows, R("holder/y", "holder", 6, RowState.NeedsYou, Shape.Agent)], "agents").State);   // an actor that needs root outranks the ones at work
    }

    [Fact]
    public void The_decisions_pane_holds_this_sessions_calls_oldest_first_a_call_once_counts_those_open_and_says_how_many_came_before_and_the_audit_link_closes_it()
    {
        var rows = new[]
        {
            R("line/q1", "line", 0, RowState.Working, figures: new Dictionary<string, long> { ["questions-earlier"] = 3 }), R("call/q1/2", "call", 2, RowState.Done, @class: "permission", children: ["request/rq-0"]),
            R("request/rq-0", "request", 1, RowState.Done, @class: "call"), R("request/rq-1", "request", 1, RowState.Waiting), R("request/rq-2", "request", 0, RowState.Done, @class: "call"),
            R("call/q1/1", "call", 3, RowState.Done, @class: "tool"), R("call/q2/1", "call", 0, subject: "q2"), R("landing-1/route/1", "call", 4, RowState.Failed, @class: "route"),
        };
        var many = Enumerable.Range(0, 55).Select(i => R($"call/q1/{i:D6}", "call", i)).Prepend(R("line/q1", "line", 0, RowState.Working, figures: new Dictionary<string, long> { ["calls-earlier"] = 7 })).ToList();

        var pane = Pane(rows, "decisions");
        var newest = Pane(many, "decisions").Members;

        Assert.Equal(["rail/questions/earlier/q1", "request/rq-1", "call/q1/2", "call/q1/1", "landing-1/route/1", "rail/calls/audit/q1"], pane.Members);
        Assert.Equal(("views.rail.calls.open", "1", RowState.NeedsYou), (pane.Detail!.Words!.Key, Arg(pane.Detail, "count"), pane.State));   // a request that waits is amber
        Assert.Equal((52, "call/q1/000005", "call/q1/000054"), (newest.Count, newest[1], newest[^2]));
        Assert.Null(Pane([R("line/q1", "line")], "decisions").Detail);   // none open: no "0 open"
    }

    [Fact]
    public void A_main_sessions_sessions_pane_lists_the_sessions_she_handed_out_each_with_its_role_cast_stages_and_only_Stop_and_a_footer_counts_those_landed_and_failed_today()
    {
        var stop = new RowAction("stop", new Words("lines.act.stop"), true);
        Row Handed(string key, RowState state, int minutes, params RowAction[] acts) =>
            R($"line/{key}", "line", minutes, state, subject: key, children: [$"part/{key}/1"]) with { Acts = [new RowAction("finish", new Words("lines.act.finish"), false), .. acts] };
        var rows = new[]
        {
            R("line/m", "line", subject: "m", @class: "main"),
            R("link/a", "link", 0, subject: "a", @class: "linked") with { Title = Text.Written("builder · atlas") }, Handed("a", RowState.Working, 1, stop), R("part/a/1", "part", 1, RowState.Working, Shape.Agent, "a", detail: Text.Written("Claude Code 1")),
            R("link/b", "link", 0, subject: "b", @class: "linked"), Handed("b", RowState.Done, 30), R("link/c", "link", 0, subject: "c", @class: "linked"), Handed("c", RowState.Failed, 20),
            R("link/d", "link", 0, subject: "d", @class: "linked"), Handed("d", RowState.Done, -3000),
            R("landing-a", "landing", 1, RowState.Working, Shape.Landing, "a", children: "landing-a/checks"), R("landing-a/checks", "requirement", 2, RowState.Working, Shape.Requirement, "a"),
        };

        var layout = Of("session/m", rows);
        var pane = Panes(layout).Single(s => s.Id == "pane/sessions");
        var first = layout.Extra.Single(r => r.Id == "line/a");

        Assert.Equal(["line/a", "line/b", "line/c", "line/d"], pane.Members);
        Assert.Equal(("builder · atlas", "Claude Code 1", RowState.Working), (first.Title.Authored, first.Detail!.Authored, first.State));   // the role and repository, the cast
        Assert.Equal(["stop"], first.Acts.Select(a => a.Verb));
        Assert.Equal(["part/a/1", "landing-a/checks"], first.Children);   // opened: the start and the stages
        Assert.Equal(("views.pane.sessions.today", "1", "1", RowState.Working), (pane.Detail!.Words!.Key, Arg(pane.Detail, "landed"), Arg(pane.Detail, "failed"), pane.State));
        Assert.Null(Panes(Of("session/m", [R("line/m", "line", subject: "m", @class: "main")])).Single(s => s.Id == "pane/sessions").Detail);   // nothing handed out: no zeros
    }

    [Fact]
    public void A_session_she_handed_out_whose_row_is_not_there_stands_in_the_sessions_pane_as_its_link_and_the_pane_is_not_reported()
    {
        var sessions = Pane([R("line/m", "line", subject: "m", @class: "main"), R("link/x", "link", subject: "x", @class: "linked"), R("link/b", "link", subject: "b", @class: "linked"), R("line/b", "line", subject: "b")], "sessions", "session/m");

        Assert.Equal(["link/x", "line/b"], sessions.Members);
        Assert.Equal("views.rail.not-reported", sessions.Detail!.Words!.Key);   // a source that did not say is not "nothing here"
    }

    [Fact]
    public void A_link_with_no_row_that_wears_how_its_session_ended_is_reported_and_one_with_neither_is_not()
    {
        var worn = Pane([R("line/m", "line", subject: "m", @class: "main"), R("link/x", "link", state: RowState.Done, subject: "x", @class: "linked")], "sessions", "session/m");
        var bare = Pane([R("line/m", "line", subject: "m", @class: "main"), R("link/x", "link", subject: "x", @class: "linked")], "sessions", "session/m");

        Assert.NotEqual("views.rail.not-reported", worn.Detail?.Words?.Key);
        Assert.Equal("views.rail.not-reported", bare.Detail!.Words!.Key);
    }

    [Fact]
    public void Homes_machine_pane_holds_what_the_machine_runs_and_holds_back_and_its_usage_pane_the_accounts_with_their_windows_under_each()
    {
        var machine = R("machine", "machine", 0, RowState.Waiting, Shape.Region, null, detail: Text.Written("1 runs"), children: ["m/1", "m/2"]);
        var rows = new[] { machine, R("m/1", "item", subject: null), R("m/2", "item", subject: null), R("a", "account", subject: null, shape: Shape.Account, children: "a/window/x"), R("a/window/x", "window", subject: "a") };

        var panes = Panes(Of("home", rows)).ToDictionary(s => s.Id);

        Assert.Equal(["m/1", "m/2"], panes["pane/machine"].Members);
        Assert.Equal((RowState.Waiting, "1 runs"), (panes["pane/machine"].State, panes["pane/machine"].Detail!.Authored));
        Assert.Equal(["a"], panes["pane/usage"].Members);
        var bare = Panes(Of("home", [])).ToDictionary(s => s.Id);
        Assert.Equal("views.rail.not-reported", bare["pane/machine"].Detail!.Words!.Key);   // a machine that is not there is not reported, never "nothing here"
        Assert.Null(bare["pane/usage"].Detail);   // no account is an empty list: the shell's toast tells of a source that failed
        Assert.Equal(Shape.Fact, panes["pane/usage"].Draw);   // an account is a line here; its windows are its opened body
    }

    [Fact]
    public void The_chip_is_worded_from_the_same_rows_one_piece_each_for_the_requirements_the_changes_and_the_agents_running()
    {
        var rows = new[]
        {
            SessionRow("part/q1/1"), R("part/q1/1", "part", 1, RowState.Working, Shape.Agent),
            R("landing-1", "landing", 1, RowState.Working, Shape.Landing, children: ["landing-1/checks", "landing-1/reader"]),
            R("landing-1/checks", "requirement", 2, RowState.Done, Shape.Requirement, @class: "check"), R("landing-1/reader", "requirement", 3, RowState.Working, Shape.Requirement, @class: "reader"),
            R("r/k-1/folder", "fact", @class: "folder"), R("r/k-1/file/1", "change", 0, @class: "file", figures: Counts(120, 30)),
        };

        var layout = Of("session/q1", rows);

        var chip = layout.Extra.Single(r => r.Kind == "chip");
        Assert.Equal(["rail/chip/q1"], layout.Regions.Single(r => r.Id == "region/rail").Own);
        var pieces = chip.Children.Select(c => layout.Extra.Single(r => r.Id == c).Title.Words!).ToList();
        Assert.Equal(["views.rail.chip.progress", "views.rail.chip.changes", "views.rail.chip.agents"], pieces.Select(p => p.Key));
        Assert.Equal(["1/2", "120/30", "1"], pieces.Select(p => string.Join('/', p.Args!.Values)));
        Assert.Equal(RowState.Working, chip.State);
    }

    [Fact]
    public void The_ring_shows_the_fullest_window_of_the_newest_part_s_account_and_opens_the_agents_pane()
    {
        Row Window(string account, string name, int share, int hours) => R($"{account}/window/{name}", "window", subject: account, shape: Shape.Fact, figures: new Dictionary<string, long> { ["share"] = share }) with { Deadline = Noon.AddHours(hours) };
        var rows = new[]
        {
            SessionRow("part/q1/1"), R("part/q1/1", "part", 1, shape: Shape.Agent), R("fact/q1/account/b", "fact", 2, @class: "account", children: "b"), R("fact/q1/account/a", "fact", 1, @class: "account", children: "a"),
            R("a", "account", shape: Shape.Account, subject: null, children: "a/window/five_hour"), Window("a", "five_hour", 90, 1),
            R("b", "account", shape: Shape.Account, subject: null, children: ["b/window/five_hour", "b/window/seven_day"]), Window("b", "five_hour", 30, 2), Window("b", "seven_day", 60, 90),
        };

        var layout = Of("session/q1", rows);

        var ring = layout.Extra.Single(r => r.Id == "ring/q1");
        Assert.Equal((60L, Noon.AddHours(90), "pane/agents"), (ring.Figures!["share"], ring.Deadline, Assert.Single(ring.Children)));
        Assert.Contains("ring/q1", layout.Regions.Single(r => r.Id == "region/composer").Own);
    }
}
