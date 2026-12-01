using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

public class PlacesTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, RowState state, int minutes = 0) =>
        new(id, kind, 1, Text.Written(id), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), []);

    static IReadOnlyList<Row> Rows() =>
    [
        Of("line/a", "line", RowState.NeedsYou, 1), Of("line/b", "line", RowState.Working, 2), Of("line/c", "line", RowState.Done, 3), Of("line/d", "line", RowState.Failed, -90),
        Of("question/1", "question", RowState.NeedsYou, 4), Of("composer/ask", "composer", RowState.Idle), Of("acct", "account", RowState.Idle),
    ];

    static Region Region(Layout layout, string id) => layout.Regions.Single(r => r.Id == id);

    [Fact]
    public void Home_stands_in_a_side_of_conversations_a_main_of_its_sections_and_a_docked_composer()
    {
        var home = Places.Of("home", Rows(), Noon, Places.Tail);

        Assert.Equal(["region/side", "region/main", "region/composer"], home.Regions.Select(r => r.Id));
        // The side lists the lines by where each stands, the earlier ones (ended before the owner left) last.
        var side = Region(home, "region/side").Sections.ToDictionary(s => s.Id, s => s.Members);
        Assert.Equal(["line/a"], side["side/waiting"]);
        Assert.Equal(["line/b"], side["side/moving"]);
        Assert.Equal(["line/c"], side["side/finished"]);
        Assert.Equal(["line/d"], side["side/earlier"]);
        Assert.Equal(["section/waiting", "section/moving", "section/finished"], Region(home, "region/main").Sections.Select(s => s.Id));
        Assert.Equal(["composer/ask"], Region(home, "region/composer").Own);
    }

    [Fact]
    public void The_shell_counts_what_waits_on_the_owner_and_what_moves_over_the_top_level_rows()
    {
        var home = Places.Of("home", Rows(), Noon, Places.Tail);

        Assert.Equal((2, 1, 1), (home.Waiting, home.Moving, home.Accounts));
    }

    [Fact]
    public void Sessions_is_not_a_place_and_the_activities_are_Home_Asks_and_Studio()
    {
        Assert.False(Places.Exists("sessions"));
        Assert.Equal(["home", "asks", "studio"], Places.Rail);
        Assert.True(Places.Exists("session/q1"));
    }

    [Fact]
    public void Home_greets_by_the_hour_of_the_day()
    {
        Assert.Equal("views.home.greeting.morning", Places.Greeting(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), TimeSpan.Zero));
        Assert.Equal("views.home.greeting.afternoon", Places.Greeting(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero), TimeSpan.Zero));
        Assert.Equal("views.home.greeting.evening", Places.Greeting(new DateTimeOffset(2026, 12, 1, 21, 0, 0, TimeSpan.Zero), TimeSpan.Zero));
    }
}
