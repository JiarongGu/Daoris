using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>Home is a board of threads: what the owner said at a repository with the sessions opened for it, once, where its most urgent session stands. A decision card of a thread
/// stands inside it and is counted; Views computes no state, it copies one from the leading session's line.</summary>
public class ThreadTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    static Row R(string id, string kind, RowState state, int minutes = 0, Shape shape = Shape.Line, string? subject = null, Text? title = null, Text? detail = null, IReadOnlyDictionary<string, long>? figures = null, string? @class = null, params string[] children) =>
        new(id, kind, 1, title ?? Text.Written(id), detail, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), null), children, shape, subject, null, null, @class, figures);

    static IReadOnlyDictionary<string, long> Sessions(long done, long total) => new Dictionary<string, long> { ["done"] = done, ["total"] = total };

    /// <summary>Thread 1: two sessions (a needs root, b works) and two cards; thread 2: one session working; thread 3: one session done after root left; thread 4: three sessions, one of whose lines is gone.</summary>
    static IReadOnlyList<Row> Board() =>
    [
        R("ask/1", "ask", RowState.Working, 0, title: Text.Written("Fix the login redirect"), figures: new Dictionary<string, long>(Sessions(0, 2)) { ["questions-earlier"] = 2 }, children: ["line/a", "line/b"]),
        R("ask/2", "ask", RowState.Working, 1, title: Text.Written("Bump the parser"), figures: Sessions(0, 1), children: ["line/c"]),
        R("ask/3", "ask", RowState.Done, 2, title: Text.Written("Add dark mode"), figures: Sessions(1, 1), children: ["line/d"]),
        R("ask/4", "ask", RowState.Working, 3, title: Text.Written("Rename things"), figures: Sessions(1, 3), children: ["line/e", "line/f", "line/gone"]),
        R("line/a", "line", RowState.NeedsYou, 5, subject: "a", title: Text.Written("api"), detail: Text.Written("atlas")), R("line/b", "line", RowState.Working, 6, subject: "b", title: Text.Written("docs"), detail: Text.Written("inkwell")),
        R("line/c", "line", RowState.Working, 1, subject: "c", detail: Text.Written("atlas")), R("line/d", "line", RowState.Done, 7, subject: "d", detail: Text.Written("atlas")),
        R("line/e", "line", RowState.Done, 8, subject: "e", detail: Text.Written("atlas")), R("line/f", "line", RowState.Working, 9, subject: "f", detail: Text.Written("inkwell")),
        R("question/1", "question", RowState.NeedsYou, 5, Shape.Card, "a"), R("question/2", "question", RowState.NeedsYou, 4, Shape.Card, "b/say-1"), R("question/3", "question", RowState.Done, 3, Shape.Card, "a"),
        R("wait/b", "wait", RowState.Waiting, 6, subject: "b", @class: "a"),
    ];

    static Dictionary<string, IReadOnlyList<string>> Side(Layout layout) => layout.Regions.Single(r => r.Id == "region/side").Sections.ToDictionary(s => s.Id, s => s.Members);

    static Row Made(Layout layout, string id) => layout.Extra.Single(r => r.Id == id);

    [Fact]
    public void A_thread_whose_words_run_past_one_line_is_marked_whole_so_the_page_draws_them_once_more_and_a_short_one_is_not()
    {
        var long1 = Text.Written("Fix the login redirect\nand then the logout one");
        var long2 = Text.Written(new string('x', 200));
        IReadOnlyList<Row> board = [R("ask/1", "ask", RowState.Idle, 0, title: long1), R("ask/2", "ask", RowState.Idle, 1, title: long2), R("ask/3", "ask", RowState.Idle, 2, title: Text.Written("Short"))];

        var home = Places.Of("home", board, Noon, Places.Tail);

        Assert.Equal(("fold whole", "fold whole", "fold"), (Made(home, "thread/1").Class, Made(home, "thread/2").Class, Made(home, "thread/3").Class));
    }

    [Fact]
    public void A_thread_stands_once_in_its_leading_sessions_band_and_arrives_open_while_it_needs_you_a_closed_one_otherwise()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        var side = Side(home);
        Assert.Equal(["thread/1"], side["side/waiting"]);   // a needs you and b works: it stands where the most urgent stands, and nowhere else
        Assert.Equal(["thread/2", "thread/4"], side["side/moving"]);   // oldest first; e is done but f still works
        Assert.Equal(["thread/3"], side["side/finished"]);
        Assert.DoesNotContain(side.Values, ids => ids.Any(id => id.StartsWith("line/", StringComparison.Ordinal)));   // a session of a thread is its child, never a row of the board
        var (needs, moves, over) = (Made(home, "thread/1"), Made(home, "thread/2"), Made(home, "thread/3"));
        Assert.Equal(("Entry", RowState.NeedsYou, "fold-open"), (needs.Shape.ToString(), needs.State, needs.Class));
        Assert.Equal((RowState.Working, "fold", RowState.Done), (moves.State, moves.Class, over.State));
        Assert.Equal(("Fix the login redirect", Noon.AddMinutes(4), "atlas, inkwell"), (needs.Title.Authored, needs.Since, needs.Detail!.Authored));   // the words; the moment of its oldest card that waits; the repositories
        Assert.Equal(Side(home)["side/waiting"], home.Regions.Single(r => r.Id == "region/main").Sections.Single(s => s.Id == "section/waiting").Members);
        Assert.Equal(("session/c", null), (home.Opens["thread/2"], home.Opens.GetValueOrDefault("line/c")));   // a thread with one session opens it
    }

    [Fact]
    public void A_card_of_a_thread_is_inside_it_oldest_first_and_counted_and_a_settled_card_is_not_a_wait()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        var thread = Made(home, "thread/1");
        Assert.Equal(["question/2", "question/1"], thread.Children.Where(c => c.StartsWith("question/", StringComparison.Ordinal)));   // the cards that wait; its say is of session b, the settled one waits for nothing
        Assert.Equal(["line/a", "line/b"], thread.Children.Where(c => c.StartsWith("line/", StringComparison.Ordinal)));   // each session as a line
        Assert.Equal(2, home.Waiting);   // a thread with two cards counts two
        Assert.DoesNotContain("question/1", Side(home)["side/waiting"]);
        Assert.Equal("session/b", home.Oldest);   // the oldest wait is the say of b
    }

    [Fact]
    public void A_thread_with_more_than_one_session_says_how_many_are_done_a_session_whose_line_is_gone_is_counted_and_has_no_child_and_what_waits_on_what_stands_in_it()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        var progress = Made(home, "thread/4/progress");
        Assert.Equal(("views.thread.progress", "1", "3", "glance"), (progress.Title.Words!.Key, progress.Title.Words.Args!["done"], progress.Title.Words.Args["total"], progress.Class));
        Assert.Equal(["thread/4/progress", "line/e", "line/f"], Made(home, "thread/4").Children);   // the gone line is in the count and has no child
        Assert.DoesNotContain(home.Extra, r => r.Id == "thread/2/progress");   // one session: nothing to count
        var edge = Made(home, "edge/b");
        Assert.Equal(("views.thread.waits-on", "docs", "api"), (edge.Title.Words!.Key, edge.Title.Words.Args!["session"], edge.Title.Words.Args["on"]));
        Assert.Contains("edge/b", Made(home, "thread/1").Children);
        Assert.Equal(home.Extra.Count, home.Extra.Select(r => r.Id).Distinct().Count());
    }

    [Fact]
    public void An_opened_thread_says_each_thing_once_one_session_is_its_title_that_opens_it_each_of_several_is_a_line_that_opens_its_session_and_earlier_questions_are_a_line()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        Assert.DoesNotContain(Made(home, "thread/2").Children, c => c.StartsWith("line/", StringComparison.Ordinal));   // its title opens its one session: a line of it would say the title, repository and wait again
        Assert.Equal("session/c", home.Opens["thread/2"]);
        Assert.Equal(("session/a", "session/b"), (home.Opens["line/a"], home.Opens["line/b"]));   // two sessions: each a line that opens its own
        var earlier = Made(home, "thread/1/earlier");
        Assert.Equal(("views.questions.earlier", "2"), (earlier.Title.Words!.Key, earlier.Title.Words.Args!["count"]));
        Assert.Contains("thread/1/earlier", Made(home, "thread/1").Children);
    }

    [Fact]
    public void A_session_that_belongs_to_no_thread_and_a_card_about_none_stand_on_the_board_as_before()
    {
        IReadOnlyList<Row> rows = [.. Board(), R("line/z", "line", RowState.Working, 2, subject: "z"), R("question/9", "question", RowState.NeedsYou, 6, Shape.Card, "nobody")];

        var side = Side(Places.Of("home", rows, Noon, Places.Tail));

        Assert.Equal(["thread/1", "question/9"], side["side/waiting"]);
        Assert.Contains("line/z", side["side/moving"]);
    }
}
