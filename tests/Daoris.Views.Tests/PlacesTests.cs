using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

public class PlacesTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, RowState state, int minutes = 0, Shape shape = Shape.Inline, string? subject = null, params string[] children) =>
        new(id, kind, 1, Text.Written(id), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), children, shape, subject);

    /// <summary>Sessions in each state; root's question about session a (it waits on the same thing the session does); a question held by a role; and what stands under or
    /// beside a session (its landing and part, a copy slot, an ask, an account), none of which is a conversation.</summary>
    static IReadOnlyList<Row> Rows() =>
    [
        Of("line/a", "line", RowState.NeedsYou, 1, subject: "a"), Of("line/b", "line", RowState.Working, 2, subject: "b"), Of("line/c", "line", RowState.Done, 3, subject: "c"),
        Of("line/d", "line", RowState.Failed, -90, subject: "d"), Of("line/e", "line", RowState.NeedsYou, 5, subject: "e"),
        Of("question/1", "question", RowState.NeedsYou, 4, Shape.Card, "a"), Of("question/2", "question", RowState.Waiting, 4, Shape.Card, "b"),
        Of("b", "landing", RowState.Working, 2, Shape.Landing, "b"), Of("part/b/1", "part", RowState.Working, 2), Of("slot/1", "copy", RowState.Working, 2),
        Of("acct", "account", RowState.Waiting), Of("composer/ask", "composer", RowState.Idle, 0, Shape.Form),
    ];

    static Region Region(Layout layout, string id) => layout.Regions.Single(r => r.Id == id);

    static Dictionary<string, IReadOnlyList<string>> Sections(Layout layout, string region) => Region(layout, region).Sections.ToDictionary(s => s.Id, s => s.Members);

    [Fact]
    public void The_side_Homes_sections_and_the_shells_counts_come_from_one_selection_of_sessions_and_roots_questions()
    {
        var home = Places.Of("home", Rows(), Noon, Places.Tail);

        Assert.Equal(["region/side", "region/main", "region/composer", "region/rail"], home.Regions.Select(r => r.Id));
        var side = Sections(home, "region/side");
        var main = Sections(home, "region/main");
        // The question names session a and stands on it, so that wait is one entry; session e waits with no question and stays; a role's question is its holder's, not root's.
        Assert.Equal(["need/question/1", "need/line/e"], side["side/waiting"]);
        Assert.Equal(["line/b"], side["side/moving"]);
        Assert.Equal(["line/c"], side["side/finished"]);
        Assert.Equal(["line/d"], side["side/earlier"]);
        Assert.Equal(side["side/waiting"], main["section/waiting"]);
        Assert.Equal((side["side/waiting"].Count, side["side/moving"].Count), (home.Waiting, home.Moving));
        Assert.Equal(["composer/ask"], Region(home, "region/composer").Own);
        Assert.Equal(1, home.Accounts);
    }

    [Fact]
    public void The_waiting_sections_are_in_state_NeedsYou_and_nothing_else_is_amber()
    {
        var home = Places.Of("home", Rows(), Noon, Places.Tail);
        var empty = Places.Of("home", [Of("line/b", "line", RowState.Working, 2, subject: "b")], Noon, Places.Tail);

        Assert.All(new[] { "side/waiting", "section/waiting" }, id => Assert.Equal(RowState.NeedsYou, Region(home, id.StartsWith("side") ? "region/side" : "region/main").Sections.Single(s => s.Id == id).State));
        Assert.DoesNotContain(Region(empty, "region/main").Sections, s => s.State == RowState.NeedsYou);   // nothing waits: no amber
    }

    [Fact]
    public void An_entry_opens_the_session_it_is_or_the_session_a_question_or_run_names()
    {
        var home = Places.Of("home", Rows(), Noon, Places.Tail);

        Assert.Equal("session/a", home.Opens["question/1"]);
        Assert.Equal("session/b", home.Opens["line/b"]);
        var said = Places.Of("home", [.. Rows(), Of("question/3", "question", RowState.NeedsYou, 6, Shape.Card, "e/say-1"), Of("question/4", "question", RowState.Done, 6, Shape.Card, "b/c0ffee")], Noon, Places.Tail);
        Assert.Equal(("session/e", "session/b"), (said.Opens["question/3"], said.Opens["question/4"]));   // by the first segment of what it is about: a session, the same for a question of its landing
        Assert.DoesNotContain("line/e", Sections(said, "region/side")["side/waiting"]);   // a builder's say at its exit stands for its stalled session: one card
    }

    static readonly IReadOnlyList<Row> Studio =
    [
        Of("acct-a", "account", RowState.Idle, 0, Shape.Account), Of("acct-b", "account", RowState.Idle, 0, Shape.Account), Of("repository/r", "repository", RowState.Idle),
        Of("composer/account", "composer", RowState.Idle, 0, Shape.Form), Of("composer/repository", "composer", RowState.Idle, 0, Shape.Form), Of("line/b", "line", RowState.Working, 2, subject: "b"),
    ];

    [Fact]
    public void The_accounts_page_lists_the_cards_by_the_rank_each_states_then_newest_first_and_a_card_with_no_rank_by_its_id()
    {
        static Row Card(string id, long rank, long at) => Of(id, "account", RowState.Idle, 0, Shape.Account) with { Figures = new Dictionary<string, long> { ["rank"] = rank, ["at"] = at } };
        var rows = new[] { Card("off-new", 2, 90), Card("out-new", 1, 80), Card("in-old", 0, 10), Card("in-new", 0, 70), Card("off-old", 2, 5), Of("composer/account", "composer", RowState.Idle, 0, Shape.Form) };

        var accounts = Region(Places.Of("settings/accounts", rows, Noon, Places.Tail), "region/main").Sections.Single(s => s.Id == "section/settings-accounts");

        Assert.Equal(["in-new", "in-old", "out-new", "off-new", "off-old"], accounts.Members);
    }

    [Fact]
    public void Within_a_rank_the_cards_stand_by_how_little_each_is_used_then_newest_first()
    {
        static Row Card(string id, long used, long at) => Of(id, "account", RowState.Idle, 0, Shape.Account) with { Figures = new Dictionary<string, long> { ["rank"] = 0, ["used"] = used, ["at"] = at } };
        var rows = new[] { Card("full", 90, 99), Card("roomy-old", 10, 1), Card("roomy-new", 10, 5), Card("half", 50, 50) };

        var accounts = Region(Places.Of("settings/accounts", rows, Noon, Places.Tail), "region/main").Sections.Single(s => s.Id == "section/settings-accounts");

        Assert.Equal(["roomy-new", "roomy-old", "half", "full"], accounts.Members);
    }

    [Fact]
    public void A_sections_composer_stands_in_a_lead_slot_of_its_own_and_not_among_its_members()
    {
        var repositories = Places.Of("settings/repositories", Studio, Noon, Places.Tail);

        var accounts = Region(Places.Of("settings/accounts", Studio, Noon, Places.Tail), "region/main").Sections.Single(s => s.Id == "section/settings-accounts");
        Assert.Equal(["composer/account"], accounts.Lead);
        Assert.Equal("beside", accounts.Class);   // the providers stand beside the list where the pane has room
        Assert.Equal(["acct-a", "acct-b"], accounts.Members);
        Assert.Equal("repository/r", repositories.Opens["repository/r"]);   // a repository's line opens its set-up
        Assert.Equal(["composer/repository"], Region(repositories, "region/main").Sections.Single(s => s.Id == "section/repositories").Lead);   // the Studio's list and add form, now Settings' Repositories
        var served = Places.Of("settings/plugins",[.. Studio, Of("plugin-row/stub/status/zeta", "plugin-row", RowState.Idle), Of("plugin-row/stub/status/alpha", "plugin-row", RowState.Working),
            Of("plugin-entry/stub/status", "plugin-entry", RowState.Idle, 0, Shape.Inline, "stub", "plugin-row/stub/status/zeta", "plugin-row/stub/status/alpha")], Noon, Places.Tail);
        Assert.Equal(["plugin-row/stub/status/zeta", "plugin-row/stub/status/alpha"], Region(served, "region/main").Sections.Single(s => s.Id == "section/plugin-rows").Members);   // a plugin's rows, in the order its entry gave
        Assert.DoesNotContain(Region(Places.Of("settings/plugins", Studio, Noon, Places.Tail), "region/main").Sections, s => s.Id == "section/plugin-rows");   // none served: no empty section
    }

    [Fact]
    public void Each_place_has_its_own_side_Homes_and_a_sessions_the_conversations_and_Settings_its_six_sections_as_links_with_no_count()
    {
        var settings = Region(Places.Of("settings/accounts", Studio, Noon, Places.Tail), "region/side").Sections;
        var home = Region(Places.Of("home", Studio, Noon, Places.Tail), "region/side").Sections;
        var session = Region(Places.Of("session/b", Studio, Noon, Places.Tail), "region/side").Sections;

        Assert.Equal(["settings", "settings/accounts", "settings/roles", "settings/risk", "settings/repositories", "settings/plugins"], settings.Where(s => s.Id != "side/back").Select(s => s.Opens));   // the six, in the design's order
        Assert.Equal(("side/back", "home"), (settings[0].Id, settings[0].Opens));   // Back to sessions on top
        Assert.All(settings, s => Assert.Empty(s.Members));   // a link states no count: a number on a nav says nothing the page does not
        Assert.False(Places.Exists("studio") || Places.Exists("settings/audit") || Places.Exists("settings/times") || Places.Exists("settings/appearance"));
        Assert.Equal(["side/moving"], home.Select(s => s.Id));
        Assert.Equal(home.Select(s => s.Id), session.Select(s => s.Id));
    }

    [Fact]
    public void A_side_with_no_conversation_says_so_in_one_section_and_a_side_lists_only_the_sections_that_hold_something()
    {
        var fresh = Region(Places.Of("home", [], Noon, Places.Tail), "region/side").Sections;

        var none = Assert.Single(fresh);
        Assert.Equal(("side/none", "views.side.empty"), (none.Id, none.Detail!.Words!.Key));
        Assert.Empty(none.Members);
    }

    [Fact]
    public void A_repositorys_set_up_counts_its_changes_in_the_plan_and_stands_what_stops_it_apart_and_only_when_something_does()
    {
        Row Plan(string id, string @class) => Of(id, "plan", RowState.Idle, subject: "r") with { Class = @class };
        IReadOnlyList<Row> rows = [Of("setup/r/apply", "setup", RowState.Failed, subject: "r"), Plan("plan/r/000", "change"), Plan("plan/r/000/after", "change"),
            Plan("plan/r/001", "change"), Plan("plan/r/002", "stop"), Of("plan/q/000", "plan", RowState.Idle, subject: "q") with { Class = "change" }];

        var stopped = Places.Of("repository/r", rows, Noon, Places.Tail);
        var ready = Places.Of("repository/r", [.. rows.Where(r => r.Class != "stop")], Noon, Places.Tail);

        var main = Region(stopped, Places.Main).Sections;
        Assert.Equal(["plan/r/000", "plan/r/001"], main.Single(s => s.Id == "section/setup-plan").Members);   // a change's own text and another repository's are not
        Assert.Equal(["setup/r/apply"], main.Single(s => s.Id == "section/setup-plan").Lead);
        Assert.Equal(RowState.Failed, main.Single(s => s.Id == "section/setup-stops").State);
        Assert.DoesNotContain(Region(ready, Places.Main).Sections, s => s.Id == "section/setup-stops");
    }

    [Fact]
    public void Home_stands_get_started_first_while_a_step_is_to_do_and_leaves_it_once_every_step_is_done()
    {
        IReadOnlyList<Row> steps = [Of("start/1", "start", RowState.Done), Of("start/2", "start", RowState.NeedsYou), Of("start/3", "start", RowState.Idle)];
        IReadOnlyList<Row> rows = [.. Rows(), .. steps];

        var first = Region(Places.Of("home", rows, Noon, Places.Tail), Places.Main).Sections[0];
        Assert.Equal(("section/get-started", "start/1,start/3"), (first.Id, string.Join(",", first.Members)));
        Assert.DoesNotContain(Region(Places.Of("home", [.. rows.Select(r => r.Kind == "start" ? r with { State = RowState.Done } : r)], Noon, Places.Tail), Places.Main).Sections, s => s.Id == "section/get-started");
    }

    [Fact]
    public void The_sessions_nested_under_her_follow_the_order_the_assistant_states_whatever_order_the_rows_arrive_in()
    {
        var main = Of("line/m", "line", RowState.Working, 0, subject: "m") with { Class = "main" };
        Row Link(string id, long order) => Of("link/" + id, "link", RowState.Idle, 0, subject: id) with { Class = "linked", Figures = new Dictionary<string, long> { ["order"] = order } };

        foreach (var arrived in new[] { new[] { Link("b", 1), Link("e", 0) }, [Link("e", 0), Link("b", 1)] })
            Assert.Equal("link/e,link/b", string.Join(",", Places.Of("home", [.. Rows(), main, .. arrived], Noon, Places.Tail).Extra.Single(r => r.Id == "thread/m").Children));
    }

    [Fact]
    public void Her_session_stands_first_in_the_side_with_the_sessions_she_opened_nested_under_it_as_linked_rows_that_stand_nowhere_else_in_the_side()
    {
        var main = Of("line/m", "line", RowState.Working, 0, subject: "m") with { Class = "main" };
        var (b, e) = (Of("link/b", "link", RowState.Idle, 0, subject: "b") with { Class = "linked" }, Of("link/e", "link", RowState.Idle, 0, subject: "e") with { Class = "linked" });
        IReadOnlyList<Row> rows = [.. Rows(), main, b, e];

        var home = Places.Of("home", rows, Noon, Places.Tail);

        var side = Region(home, "region/side").Sections;
        Assert.Equal(("side/main", "thread/m"), (side[0].Id, string.Join(",", side[0].Members)));
        Assert.DoesNotContain(side.Skip(1), s => s.Members.Contains("line/b") || s.Members.Contains("line/e") || s.Members.Contains("line/m"));
        Assert.Equal(["need/question/1", "need/line/e"], side.Single(s => s.Id == "side/waiting").Members);   // what needs root is still said once, as a need
        var thread = home.Extra.Single(r => r.Id == "thread/m");
        Assert.Equal(("link/b,link/e", "session/m", RowState.NeedsYou), (string.Join(",", thread.Children), thread.Opens, thread.State));   // the glyph rolls up by the judged order
        var linked = home.Extra.Where(r => r.Kind == "link").ToDictionary(r => r.Id);
        Assert.Equal((RowState.Working, "session/b", RowState.NeedsYou, "session/e"), (linked["link/b"].State, linked["link/b"].Opens, linked["link/e"].State, linked["link/e"].Opens));   // live: each reads its session's own row
        Assert.Equal(1, home.Moving);   // she is no working conversation of her own, and the status bar's count is the sessions'
    }

    [Fact]
    public void Home_greets_by_the_hour_of_the_day()
    {
        Assert.Equal("views.home.greeting.morning", Places.Greeting(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), TimeSpan.Zero));
        Assert.Equal("views.home.greeting.afternoon", Places.Greeting(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero), TimeSpan.Zero));
        Assert.Equal("views.home.greeting.evening", Places.Greeting(new DateTimeOffset(2026, 12, 1, 21, 0, 0, TimeSpan.Zero), TimeSpan.Zero));
    }
}
