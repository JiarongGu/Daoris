using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The session rail's cards: which rows of the line each holds and in what order, the figures they carry, the chip worded from the same rows,
/// and an empty card told apart from one nothing reports on.</summary>
public class RailCardsTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row R(string id, string kind, int minutes = 0, RowState state = RowState.Idle, Shape shape = Shape.Line, string? subject = "q1", string? @class = null, Text? detail = null, IReadOnlyDictionary<string, long>? figures = null, params string[] children) =>
        new(id, kind, 1, Text.Written(id), detail, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), null), children, shape, subject, null, null, @class, figures);

    static Dictionary<string, long> Counts(int added, int removed) => new() { ["added"] = added, ["removed"] = removed };

    static Row Line(params string[] parts) => R("line/q1", "line", 0, RowState.Working, children: parts);

    static Section Card(IEnumerable<Row> rows, string id) =>
        Places.Of("session/q1", [.. rows], Noon, Places.Tail).Regions.Single(r => r.Id == "region/rail").Sections.Single(s => s.Id == id);

    static string Arg(Text? text, string name) => text!.Words!.Args![name];

    [Fact]
    public void The_environment_card_holds_the_repository_the_copy_and_the_access_of_this_line_and_nothing_the_agents_card_holds()
    {
        var rows = new[]
        {
            Line("part/q1/1"), R("part/q1/1", "part", shape: Shape.Agent),
            R("fact/q1/access", "fact", @class: "access"), R("r/k-1/folder", "fact", @class: "folder"), R("fact/q1/repo", "fact", @class: "repo"),
            R("fact/q2/repo", "fact", @class: "repo", subject: "q2"),
        };

        var card = Card(rows, "rail/environment");

        Assert.Equal(["fact/q1/repo", "r/k-1/folder", "fact/q1/access"], card.Members);   // a part is drawn once, by the agents card
        Assert.Equal(Shape.Fact, card.Draw);
    }

    [Fact]
    public void The_agents_card_adds_the_readers_the_holders_and_the_held_processes_of_this_line_to_its_parts_oldest_first()
    {
        var rows = new[]
        {
            Line("part/q1/1"), R("part/q1/1", "part", 1, shape: Shape.Agent, state: RowState.Working),
            R("landing-1/reader/agent", "reader", 5, RowState.Working, Shape.Agent), R("holder/x", "holder", 3, RowState.Working, Shape.Agent),
            R("landing-1/checks/process", "process", 4, RowState.Working, Shape.Agent), R("holder/other", "holder", 2, RowState.Working, Shape.Agent, "q2"),
        };

        var card = Card(rows, "rail/agents");

        Assert.Equal(["part/q1/1", "holder/x", "landing-1/checks/process", "landing-1/reader/agent"], card.Members);
        Assert.Equal(("views.rail.working", "4"), (card.Detail!.Words!.Key, Arg(card.Detail, "count")));   // the part, the holder, the process and the reader all work
    }

    [Fact]
    public void The_progress_card_is_the_requirements_of_the_lines_run_in_the_run_order_and_counts_those_done()
    {
        var rows = new[]
        {
            Line(), R("landing-1", "landing", 1, RowState.Working, Shape.Landing, children: ["landing-1/reader", "landing-1/checks"]),
            R("landing-1/checks", "requirement", 2, RowState.Done, Shape.Requirement, @class: "check"), R("landing-1/reader", "requirement", 3, RowState.Working, Shape.Requirement, @class: "reader"),
            R("landing-9/checks", "requirement", 3, RowState.Done, Shape.Requirement, "q2"),
        };

        var card = Card(rows, "rail/progress");

        Assert.Equal(["landing-1/reader", "landing-1/checks"], card.Members);
        Assert.Equal(("views.rail.progress", "1", "2"), (card.Detail!.Words!.Key, Arg(card.Detail, "done"), Arg(card.Detail, "total")));
        Assert.Equal(Shape.Requirement, card.Draw);
    }

    [Fact]
    public void The_changes_card_lists_commits_then_files_states_the_counts_the_checks_and_where_the_line_landed()
    {
        var rows = new[]
        {
            Line(), R("landing-1", "landing", 1, RowState.Working, Shape.Landing, children: ["landing-1/checks", "landing-1/reader"]),
            R("landing-1/checks", "requirement", 2, RowState.Done, Shape.Requirement, @class: "check"), R("landing-1/reader", "requirement", 3, RowState.Working, Shape.Requirement, @class: "reader"),
            R("r/k-1/folder", "fact", @class: "folder"), R("r/k-1/commit/b", "change", 6, @class: "commit"), R("r/k-1/commit/a", "change", 5, @class: "commit"),
            R("r/k-1/file/2", "change", 0, @class: "file", figures: Counts(10, 2)), R("r/k-1/file/1", "change", 0, @class: "file", figures: Counts(3, 0)),
            R("fact/q1/landed", "fact", @class: "landed"),
        };

        var card = Card(rows, "rail/changes");

        Assert.Equal(["r/k-1/commit/a", "r/k-1/commit/b", "r/k-1/file/1", "r/k-1/file/2", "rail/checks/q1", "fact/q1/landed"], card.Members);
        Assert.Equal(("views.rail.changes", "13", "2"), (card.Detail!.Words!.Key, Arg(card.Detail, "added"), Arg(card.Detail, "removed")));
        var checks = Places.Of("session/q1", rows, Noon, Places.Tail).Extra.Single(r => r.Id == "rail/checks/q1");
        Assert.Equal(("views.rail.checks", "1", "1"), (checks.Title.Words!.Key, Arg(checks.Title, "done"), Arg(checks.Title, "total")));   // the gates alone: the reader is in the progress figure, not here
    }

    [Fact]
    public void A_card_nothing_reports_on_says_so_where_one_with_nothing_in_it_is_just_empty()
    {
        var none = new[] { Line() };
        var copy = new[] { Line(), R("r/k-1/folder", "fact", @class: "folder") };

        Assert.Equal("views.rail.not-reported", Card(none, "rail/changes").Detail!.Words!.Key);
        Assert.Equal("views.rail.changes", Card(copy, "rail/changes").Detail!.Words!.Key);   // a copy is held and nothing differs: the figures are +0 -0
        Assert.Equal("views.rail.changes", Card([Line(), R("landed/l/file/1", "change", 0, @class: "file", figures: Counts(1, 0))], "rail/changes").Detail!.Words!.Key);   // landed, its copy returned
        Assert.Equal("views.rail.changes.landing", Card([Line(), R("fact/q1/landed", "fact", @class: "landed")], "rail/changes").Detail!.Words!.Key);   // landed, its copy not yet returned: read once it is
        Assert.DoesNotContain(Card(copy, "rail/changes").Members, m => m.StartsWith("r/k-1/file"));
        Assert.Null(Card(none, "rail/progress").Detail);   // no landing yet: an empty card, not a report that is missing
    }

    [Fact]
    public void The_chip_is_worded_from_the_same_rows_one_piece_each_for_the_requirements_the_changes_and_the_agents_running()
    {
        var rows = new[]
        {
            Line("part/q1/1"), R("part/q1/1", "part", 1, RowState.Working, Shape.Agent),
            R("landing-1", "landing", 1, RowState.Working, Shape.Landing, children: ["landing-1/checks", "landing-1/reader"]),
            R("landing-1/checks", "requirement", 2, RowState.Done, Shape.Requirement, @class: "check"), R("landing-1/reader", "requirement", 3, RowState.Working, Shape.Requirement, @class: "reader"),
            R("r/k-1/folder", "fact", @class: "folder"), R("r/k-1/file/1", "change", 0, @class: "file", figures: Counts(120, 30)),
        };

        var layout = Places.Of("session/q1", rows, Noon, Places.Tail);

        var chip = layout.Extra.Single(r => r.Kind == "chip");
        Assert.Equal(["rail/chip/q1"], layout.Regions.Single(r => r.Id == "region/rail").Own);
        var pieces = chip.Children.Select(c => layout.Extra.Single(r => r.Id == c).Title.Words!).ToList();
        Assert.Equal(["views.rail.chip.progress", "views.rail.chip.changes", "views.rail.chip.agents"], pieces.Select(p => p.Key));
        Assert.Equal(["1/2", "120/30", "1"], pieces.Select(p => string.Join('/', p.Args!.Values)));
        Assert.Equal(RowState.Working, chip.State);
    }

    [Fact]
    public void The_calls_card_holds_this_lines_calls_oldest_first_a_call_once_with_its_request_under_it_counts_those_open_and_says_how_many_calls_and_questions_came_before()
    {
        var rows = new[]
        {
            R("line/q1", "line", 0, RowState.Working, figures: new Dictionary<string, long> { ["questions-earlier"] = 3 }), R("call/q1/2", "call", 2, RowState.Done, @class: "permission", children: ["request/rq-0"]),
            R("request/rq-0", "request", 1, RowState.Done, @class: "call"), R("request/rq-1", "request", 1, RowState.Waiting), R("request/rq-2", "request", 0, RowState.Done, @class: "call"),   // its call no longer shown: counted with it
            R("call/q1/1", "call", 3, RowState.Done, @class: "tool"), R("call/q2/1", "call", 0, subject: "q2"), R("landing-1/route/1", "call", 4, RowState.Failed, @class: "route"),
        };
        var many = Enumerable.Range(0, 55).Select(i => R($"call/q1/{i:D6}", "call", i)).Prepend(R("line/q1", "line", 0, RowState.Working, figures: new Dictionary<string, long> { ["calls-earlier"] = 7 })).ToList();

        var card = Card(rows, "rail/calls");
        var bounded = Places.Of("session/q1", many, Noon, Places.Tail);
        var newest = bounded.Regions.Single(r => r.Id == "region/rail").Sections.Single(s => s.Id == "rail/calls").Members;

        Assert.Equal(["rail/questions/earlier/q1", "request/rq-1", "call/q1/2", "call/q1/1", "landing-1/route/1", "rail/calls/audit/q1"], card.Members);   // the request a call answered stands under that call alone
        var questions = Places.Of("session/q1", rows, Noon, Places.Tail).Extra.Single(r => r.Id == card.Members[0]).Title;   // the questions about the line Work no longer shows
        Assert.Equal(("views.questions.earlier", "3"), (questions.Words!.Key, Arg(questions, "count")));
        Assert.Equal(("views.rail.calls.open", "1"), (card.Detail!.Words!.Key, Arg(card.Detail, "count")));
        Assert.Equal((52, "call/q1/000005", "call/q1/000054", "rail/calls/audit/q1"), (newest.Count, newest[1], newest[^2], newest[^1]));
        Assert.Equal(("views.rail.calls.earlier", "12"), (bounded.Extra.Single(r => r.Id == newest[0]).Title.Words!.Key, Arg(bounded.Extra.Single(r => r.Id == newest[0]).Title, "count")));   // five held back here, seven the line no longer shows
    }

    [Fact]
    public void The_context_mcp_and_usage_cards_hold_what_each_part_reports_and_the_ring_shows_the_fullest_window_of_the_newest_part_s_account()
    {
        Dictionary<string, long> F(params (string, long)[] figures) => figures.ToDictionary(f => f.Item1, f => f.Item2);
        Row Window(string account, string name, int share, int hours) => R($"{account}/window/{name}", "window", subject: account, shape: Shape.Fact, figures: F(("share", share))) with { Deadline = Noon.AddHours(hours) };
        Row Server(string id, string name, string subject = "q1") => R(id, "server", 1, RowState.Done, Shape.Fact, subject) with { Title = Text.Written(name) };
        var rows = new[]
        {
            Line("part/q1/1", "part/q1/2"), R("part/q1/1", "part", 1, shape: Shape.Agent), R("part/q1/2", "part", 2, shape: Shape.Agent),
            R("context/q1/1", "context", 1, shape: Shape.Fact, figures: F(("share", 7))), R("context/q1/2", "context", 2, shape: Shape.Fact, detail: Text.Of("lines.not-kept")),
            R("mcp/q1/1", "mcp", 1, shape: Shape.Fact, figures: F(("servers", 1)), children: "server/q1/1/daoris"), R("mcp/q1/2", "mcp", 2, shape: Shape.Fact, figures: F(("servers", 2)), children: ["server/q1/2/daoris", "server/q1/2/files"]),
            Server("server/q1/1/daoris", "daoris"), Server("server/q1/2/daoris", "daoris"), Server("server/q1/2/files", "files"), Server("server/q2/1/other", "other", "q2"),
            R("usage/q1/1", "usage", 1, shape: Shape.Fact, figures: F(("input", 10), ("cached", 20), ("output", 3))), R("usage/q1/2", "usage", 2, shape: Shape.Fact, figures: F(("input", 1), ("cached", 2), ("output", 3))),
            R("fact/q1/account/b", "fact", 2, @class: "account", children: "b"), R("fact/q1/account/a", "fact", 1, @class: "account", children: "a"),
            R("a", "account", shape: Shape.Account, subject: null, children: "a/window/five_hour"), Window("a", "five_hour", 90, 1),
            R("b", "account", shape: Shape.Account, subject: null, children: ["b/plan", "b/window/five_hour", "b/window/seven_day"]), R("b/plan", "plan", subject: "b", shape: Shape.Fact),
            Window("b", "five_hour", 30, 2), Window("b", "seven_day", 60, 90),
        };
        var layout = Places.Of("session/q1", rows, Noon, Places.Tail);

        var context = Card(rows, "rail/context");
        Assert.Equal(("context/q1/1 context/q1/2", "lines.not-kept"), (string.Join(' ', context.Members), context.Detail!.Words!.Key));   // the card says what its newest part's row says
        var mcp = Card(rows, "rail/mcp");
        Assert.Equal(["mcp/q1/1", "mcp/q1/2", "rail/mcp/own/q1"], mcp.Members);   // a row a part, and one line for the servers the agents bring of their own
        Assert.Equal(("views.rail.mcp", "2"), (mcp.Detail!.Words!.Key, Arg(mcp.Detail, "count")));   // servers, not rows across parts
        Assert.Equal("views.rail.mcp.own", layout.Extra.Single(r => r.Id == "rail/mcp/own/q1").Title.Words!.Key);
        var usage = Card(rows, "rail/usage");
        Assert.Equal(["usage/q1/1", "usage/q1/2", "fact/q1/account/a", "a/window/five_hour", "fact/q1/account/b", "b/window/five_hour", "b/window/seven_day"], usage.Members);   // each account ahead of its windows
        Assert.Equal(("views.rail.tokens", "39"), (usage.Detail!.Words!.Key, Arg(usage.Detail, "total")));
        // The ring under the composer: the newest part's account (b), its fullest window, opening the usage card.
        var ring = layout.Extra.Single(r => r.Id == "ring/q1");
        Assert.Equal((60L, Noon.AddHours(90), "rail/usage"), (ring.Figures!["share"], ring.Deadline, Assert.Single(ring.Children)));
        Assert.Contains("ring/q1", layout.Regions.Single(r => r.Id == "region/composer").Own);

        // A long line's cards hold its newest ten parts and say how many came before; tokens are summed past int's range.
        var many = Enumerable.Range(1, 12).SelectMany(i => new[] { "context", "mcp", "usage" }.Select(k => R($"{k}/q1/{i}", k, i, shape: Shape.Fact, figures: F(("input", 3_000_000_000))))).Prepend(Line()).ToList();
        var bounded = Places.Of("session/q1", many, Noon, Places.Tail);
        foreach (var card in new[] { "context", "mcp", "usage" })
        {
            var members = bounded.Regions.Single(r => r.Id == "region/rail").Sections.Single(s => s.Id == $"rail/{card}").Members;
            var earlier = bounded.Extra.Single(r => r.Id == members[0]).Title;
            Assert.Equal((11, $"{card}/q1/3", $"{card}/q1/12", "views.rail.parts.earlier", "2"), (members.Count, members[1], members[^1], earlier.Words!.Key, Arg(earlier, "count")));
        }
        Assert.Equal("36,000,000,000", Arg(Card(many, "rail/usage").Detail, "total"));
    }
}