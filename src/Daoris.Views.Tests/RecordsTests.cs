using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The records in Settings and Home: the rules a person made first and newest first (a Never among them) and the starting rules in a closed fold, the audit page and its filter to one session, the rail's link into it, the machine
/// beside Home's board, and a list said in the reader's language.</summary>
public class RecordsTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, Shape shape, string? subject, int minutes = 0, string? opens = null, string? @class = null, params (string, long)[] figures) =>
        new(id, kind, 1, Text.Written(id), null, RowState.Idle, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), [], shape, subject, opens, null, @class,
            figures.ToDictionary(f => f.Item1, f => f.Item2));

    static Row Rule(string id, int madeMinutes, bool seed = false) => Of(id, "rule", Shape.Entry, "risk", 0, null, "fold", ("made", Noon.AddMinutes(madeMinutes).ToUnixTimeMilliseconds()), ("seed", seed ? 1 : 0));

    [Fact]
    public void Rules_you_made_stand_first_newest_first_a_never_among_them_then_the_acts_and_the_starting_rules_in_a_closed_fold_and_a_filter_from_four()
    {
        var rows = new[] { Rule("rule/old", -30), Rule("rule/never", 10), Rule("rule/seed1", -9000, seed: true), Rule("rule/mid", -5), Of("risk/spend.money", "setting", Shape.Setting, "risk", @class: "root") };

        var risk = Places.Of("settings/risk", rows, DateTimeOffset.MinValue, 50).Regions.Single(r => r.Id == Places.Main).Sections;

        Assert.Equal(["section/settings-grown", "section/settings-root", "section/settings-role", "section/settings-none", "section/settings-seeds", "section/settings-audit"], risk.Select(s => s.Id));
        Assert.Equal(["rule/never", "rule/mid", "rule/old"], risk[0].Members);   // a rule a Never wrote is the newest: first
        Assert.Equal(["rule/seed1"], risk[4].Members);
        Assert.Equal(("fold", null), (risk[4].Class, risk[0].Class));
        var four = Places.Of("settings/risk", [.. rows, Rule("rule/x", -40)], DateTimeOffset.MinValue, 50).Regions.Single(r => r.Id == Places.Main).Sections[0];
        Assert.Equal("filter rules", four.Class);
    }

    [Fact]
    public void The_audit_is_a_page_under_permissions_newest_first_with_what_is_not_shown_counted_and_its_session_filter_keeps_that_sessions_lines()
    {
        var rows = new[]
        {
            Of("audit/d1", "decided", Shape.Entry, "audit", 1, "session/s1", "fold"), Of("audit/d2", "decided", Shape.Entry, "audit", 3, "session/s2", "fold"), Of("audit/r1", "decided", Shape.Entry, "audit", 2, "session/s1", "fold"),
            Of("audit/earlier", "audit-earlier", Shape.Fact, "audit"),
        };

        var all = Places.Of("settings/risk", rows, DateTimeOffset.MinValue, 50);
        var one = Places.Of("settings/risk/s1", rows, DateTimeOffset.MinValue, 50);

        var page = all.Regions.Single(r => r.Id == Places.Main).Sections.Single(s => s.Id == "section/settings-audit");   // History, the last section of Permissions
        Assert.Equal("section/settings-audit", all.Regions.Single(r => r.Id == Places.Main).Sections[^1].Id);
        Assert.Equal(["audit/d2", "audit/r1", "audit/d1"], page.Members);
        Assert.Equal(("filter audit", "audit/earlier"), (page.Class, page.Detail is null ? null : "audit/earlier"));
        Assert.Equal(["audit/r1", "audit/d1"], one.Regions.Single(r => r.Id == Places.Main).Sections.Single(s => s.Id == "section/settings-audit").Members);
        Assert.True(Places.Exists("settings/risk/s1") && Places.Exists("settings/plugins") && !Places.Exists("settings/machine") && !Places.Exists("settings/audit"));
    }

    [Fact]
    public void The_rails_acts_card_ends_with_a_link_to_the_audit_filtered_to_its_session()
    {
        var rows = new[] { Of("line/q1", "line", Shape.Line, "q1", 0), Of("call/q1/1", "call", Shape.Line, "q1", 1) };

        var layout = Places.Of("session/q1", rows, Noon, Places.Tail);

        var calls = layout.Regions.Single(r => r.Id == "region/rail").Sections.Single(s => s.Id == "rail/calls").Members;
        var link = layout.Extra.Single(r => r.Id == calls[^1]);
        Assert.Equal(("settings/risk/q1", "views.rail.calls.audit"), (link.Opens, link.Title.Words!.Key));
    }

    [Fact]
    public void Homes_board_has_the_machine_beside_it_and_a_status_item_says_what_runs_and_what_waits()
    {
        var machine = Of("machine", "machine", Shape.Region, null, figures: [("running", 2), ("waiting", 1)]) with { State = RowState.Waiting };

        var home = Places.Of("home", [machine], Noon, Places.Tail);

        Assert.Equal(["machine"], home.Regions.Single(r => r.Id == Places.Main).Own);
    }

    [Fact]
    public void A_list_is_joined_in_the_readers_language_the_comma_of_a_sentence_in_English_and_the_enumeration_mark_in_Chinese()
    {
        var words = Lexicon.Of([typeof(ViewService).Assembly]);
        var list = new Text(new Words("views.session.earlier", new Dictionary<string, string> { ["count"] = Words.List(["a.cs", "b.cs", "c.cs"]) }), null);

        Assert.Contains("a.cs, b.cs, c.cs", words.Say(list, "en"));
        Assert.Contains("a.cs、b.cs、c.cs", words.Say(list, "zh-Hans"));
    }
}
