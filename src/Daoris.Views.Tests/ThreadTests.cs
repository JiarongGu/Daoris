using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The side list holds a thread (what the owner said at a repository with the sessions opened for it) once, where its leading session stands; what needs the owner stands as the waits themselves.
/// Views computes no state, it copies one from the leading session's line.</summary>
public class ThreadTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    static Row R(string id, string kind, RowState state, int minutes = 0, Shape shape = Shape.Line, string? subject = null, Text? title = null, Text? detail = null, IReadOnlyDictionary<string, long>? figures = null, string? @class = null, params string[] children) =>
        new(id, kind, 1, title ?? Text.Written(id), detail, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), null), children, shape, subject, null, null, @class, figures);

    static IReadOnlyList<Row> Board() =>
    [
        R("ask/1", "ask", RowState.Working, 0, title: Text.Written("Fix the login redirect"), children: ["line/a", "line/b"]),
        R("ask/2", "ask", RowState.Working, 1, title: Text.Written("Bump the parser"), children: ["line/c"]),
        R("ask/3", "ask", RowState.Done, 2, title: Text.Written("Add dark mode"), children: ["line/d"]),
        R("line/a", "line", RowState.NeedsYou, 5, subject: "a", title: Text.Written("api"), detail: Text.Written("atlas")), R("line/b", "line", RowState.Working, 6, subject: "b", title: Text.Written("docs"), detail: Text.Written("inkwell")),
        R("line/c", "line", RowState.Working, 1, subject: "c", detail: Text.Written("atlas")), R("line/d", "line", RowState.Done, 7, subject: "d", detail: Text.Written("atlas")),
        R("question/1", "question", RowState.NeedsYou, 5, Shape.Card, "a"), R("question/2", "question", RowState.NeedsYou, 4, Shape.Card, "b/say-1"), R("question/3", "question", RowState.Done, 3, Shape.Card, "a"),
    ];

    static Dictionary<string, IReadOnlyList<string>> Side(Layout layout) => layout.Regions.Single(r => r.Id == "region/side").Sections.ToDictionary(s => s.Id, s => s.Members);

    static Row Made(Layout layout, string id) => layout.Extra.Single(r => r.Id == id);

    [Fact]
    public void A_thread_stands_once_in_its_leading_sessions_band_and_arrives_open_while_it_needs_you_a_closed_one_otherwise()
    {
        var home = Places.Of("home", Board(), Noon, Places.Tail);

        var side = Side(home);
        Assert.Equal(["need/question/2", "need/question/1"], side["side/waiting"]);   // a thread that needs you stands as each wait it holds, soonest first, and in no other band
        Assert.Equal(["thread/2"], side["side/moving"]);
        Assert.Equal(["thread/3"], side["side/finished"]);
        var (moves, over) = (Made(home, "thread/2"), Made(home, "thread/3"));
        Assert.Equal((RowState.Working, "fold", RowState.Done), (moves.State, moves.Class, over.State));
        Assert.Equal(("session/c", null), (home.Opens["thread/2"], home.Opens.GetValueOrDefault("line/c")));   // a thread with one session opens it
    }
}
