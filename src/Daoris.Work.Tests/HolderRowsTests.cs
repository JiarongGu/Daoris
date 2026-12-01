using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What the holder of a role asked about a line is, for the session rail: an actor at work on that line while its question stands.</summary>
public class HolderRowsTests
{
    [Fact]
    public void A_holder_asked_about_a_line_is_an_actor_of_that_line_while_the_question_stands_and_none_once_it_is_answered()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var question = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1");
        var holder = new Holder("reviewer", "m/w/r", "stub", "any", "stub-large");
        var owner = new Question("asker", "m", null, true, "may I?", "a", "b", "c", "d", t.AddHours(1), "line-1");
        QuestionState Open(string id, Question asked, string held, Holder? by) => new(id, id, asked, held, by, [], null, 1, t, null);
        var states = new[]
        {
            Open("q1", question, "role", holder), Open("q2", owner, "owner", null),
            Open("q3", question, "role", holder) with { Answer = new QuestionAnswer(new QuestionId("q3"), Outcome.Pass, "yes", "s", "stub-large") },
        };

        var rows = WorkRows.HolderRows(states, t);

        var row = Assert.Single(rows);
        Assert.Equal(("holder", Shape.Agent, "line-1", "reviewer", RowState.Working), (row.Kind, row.Shape, row.Subject, row.Title.Authored, row.State));
        Assert.Equal(("work.holder.on", "stub", "any"), (row.Detail!.Words!.Key, row.Detail.Words.Args!["agent"], row.Detail.Words.Args["account"]));
        Assert.Equal(t, row.Since);
    }
}
