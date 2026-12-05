using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What the permission card's row says (slice 1 of the window design): who wants what and where, until when, and the answers it keeps.</summary>
public class CardTests
{
    static readonly DateTimeOffset T = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    static Row Card(Question q) => WorkRows.QuestionRows([new QuestionState("q1", "q1", q, "root", null, [], null, 1, T, null, null)], id => new Words("actor." + id), _ => true, _ => true).Single(r => r.Kind == "question");

    static Question Asked(string? act = Call.Run, string place = "machine/ws/repo") =>
        new("line:l:ask-1", "m", null, true, "w", "on", "off", "line/l", "door", T.AddMinutes(8), "l") { ActKind = act, Place = place, Principal = "builder", Evidence = "npm test", AskerActor = "builder" };

    [Fact]
    public void A_permission_card_names_who_wants_what_and_where_by_the_tool_asked_and_a_card_at_the_machine_names_no_repository()
    {
        var run = Card(Asked() with { Tool = "Bash" }).Title.Words!;
        Assert.Equal(("work.headline.run", "work.headline.who.in", "role.builder", "ws/repo"), (run.Key, run.Parts!["who"].Key, run.Parts["who"].Parts!["role"].Key, run.Parts["who"].Parts!["place"].Args!["name"]));
        var edit = Card(Asked() with { Tool = "Edit", Places = "a.cs, b.cs" }).Title.Words!;
        Assert.Equal(("work.headline.edit", "2"), (edit.Key, edit.Args!["n"]));
        var use = Card(Asked() with { Tool = "WebFetch" }).Title.Words!;
        Assert.Equal(("work.headline.use", "WebFetch"), (use.Key, use.Args!["tool"]));
        var here = Card(Asked(place: "machine")).Title.Words!;
        Assert.Equal(("work.headline.run", "work.headline.who.here"), (here.Key, here.Parts!["who"].Key));   // no tool named is a command
    }

    [Fact]
    public void A_permission_card_carries_its_deadline_for_the_chip_and_no_sentence_about_its_buttons_and_a_lapsed_grant_says_so_alone()
    {
        var card = Card(Asked());
        Assert.Equal((T.AddMinutes(8), null), (card.Deadline, card.Detail));
        var lapsed = Card(Asked() with { Ended = T.AddMinutes(-5) }).Detail!.Words!;
        Assert.Equal(("work.permission.ended", T.AddMinutes(-5)), (lapsed.Key, lapsed.Times!["until"]));
    }

    [Fact]
    public void Only_the_plain_wait_on_root_is_marked_denied_at_its_deadline_not_a_machine_wait_nor_a_vacancy_nor_a_holders_turn()
    {
        Row Of(string held, DateTimeOffset? vacant = null, Func<string, (string, Words, DateTimeOffset)?>? machine = null) =>
            WorkRows.QuestionRows([new QuestionState("q1", "q1", Asked(), held, null, [], null, 1, T, null, vacant)], id => new Words("actor." + id), _ => true, _ => true, machine: machine).Single(r => r.Kind == "question");
        Assert.Equal("denied,denied,,,", string.Join(",", new[] { Of("root").Class, Of("exit").Class, Of("vacant", T.AddHours(1)).Class, Of("role").Class,
            Of("role", machine: _ => ("m", new Words("w"), T.AddMinutes(3))).Class }));
    }

    [Fact]
    public void A_judgement_keeps_yes_and_no_and_a_grant_or_a_configure_keeps_once_and_no_each_with_no_menu_and_no_rule_field()
    {
        var land = Card(Asked(IReviews.Land));
        Assert.Equal(["work.act.yes", "work.act.no"], land.Acts.Select(a => a.Label.Key));
        foreach (var act in new[] { Acts.Grant })   // a configure card's Once and No are held by ActTests
        {
            var card = Card(Asked(act) with { Suggestion = new("builder", ["x"]) });
            Assert.Equal(["yes", "no"], card.Acts.Select(a => a.Verb));
            Assert.Equal(["work.act.once", "work.act.no"], card.Acts.Select(a => a.Label.Key));
            Assert.Null(card.Form);
            Assert.All(card.Acts, a => Assert.Null(a.Menu));
        }
    }
}
