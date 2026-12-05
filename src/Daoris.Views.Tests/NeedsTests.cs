using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>What needs the owner, said once: every wait a line of its own, soonest deadline first, one count for the strip, Home and the side list, and no state word repeated on a line the heading says it for.</summary>
public class NeedsTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    static Row R(string id, string kind, RowState state, int minutes, Shape shape = Shape.Line, string? subject = null, DateTimeOffset? deadline = null) =>
        new(id, kind, 1, Text.Written(id), Text.Written("atlas"), state, null, Noon.AddMinutes(minutes), deadline, [], new Evidence("read", Noon.AddMinutes(minutes), null), [], shape, subject, null, null, null, null);

    /// <summary>A builder with no card (older), a card due in ten minutes (newer) and one due in three (newest), a step that waits (a signed-out account), and a session at work.</summary>
    static IReadOnlyList<Row> Board() =>
    [
        R("line/a", "line", RowState.NeedsYou, 1, subject: "a"), R("line/b", "line", RowState.NeedsYou, 2, subject: "b"), R("line/c", "line", RowState.NeedsYou, 3, subject: "c"), R("line/w", "line", RowState.Working, 4, subject: "w"),
        R("question/b", "question", RowState.NeedsYou, 2, Shape.Card, "b", Noon.AddMinutes(10)), R("question/c", "question", RowState.NeedsYou, 3, Shape.Card, "c", Noon.AddMinutes(3)),
        R("start/accounts", "start", RowState.NeedsYou, 4, Shape.Item),
    ];

    static IReadOnlyList<string> Members(Layout layout, string region, string section) => layout.Regions.Single(r => r.Id == region).Sections.Single(s => s.Id == section).Members;

    [Fact]
    public void Needs_you_stands_soonest_deadline_first_then_what_has_none_oldest_first()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        Assert.Equal(["need/question/c", "need/question/b", "need/line/a", "need/start/accounts"], Members(home, "region/main", "section/waiting"));   // the card due in three minutes is first though it is the newest
        Assert.Equal(Members(home, "region/main", "section/waiting"), Members(home, "region/side", "side/waiting"));
    }

    [Fact]
    public void One_count_is_the_length_of_the_list_in_the_strip_on_Home_and_in_the_side_and_the_step_that_waits_is_in_it_once()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        Assert.Equal((4, 4), (home.Waiting, Members(home, "region/main", "section/waiting").Count));
        Assert.DoesNotContain(home.Regions.Single(r => r.Id == "region/main").Sections, s => s.Id == "section/get-started");   // its one step waits, so it stands in Needs you and not again in Get started
        Assert.Equal(["section/waiting"], home.Regions.Single(r => r.Id == "region/main").Sections.Select(s => s.Id));   // Running, Finished and Earlier are the side list's alone
    }

    [Fact]
    public void Each_wait_is_stated_by_its_heading_alone_the_first_open_and_the_others_closed()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        var entries = Members(home, "region/main", "section/waiting").Select(id => home.Extra.Single(r => r.Id == id)).ToList();
        Assert.All(entries, e => Assert.Equal((Shape.Entry, RowState.NeedsYou), (e.Shape, e.State)));
        Assert.Equal(["stated fold-open", "stated fold", "stated fold", "stated fold"], entries.Select(e => e.Class));
        Assert.Equal(["session/c", "session/b", "session/a"], entries.Take(3).Select(e => home.Opens[e.Id]));   // a title opens the session it is about
        Assert.Equal(["question/c"], entries[0].Children);   // the card stands inside its line, not beside it
    }
}
