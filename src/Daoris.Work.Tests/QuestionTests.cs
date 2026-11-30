using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class QuestionTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly DateTimeOffset Deadline = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    static readonly Channel Holder = new(Door.SessionKey, "reader-1");

    static Question ToRole(string role = "reader", string place = "machine/ws/repo", string asker = "builder-1") =>
        new(asker, "sonnet", role, false, "Is this change sound?", "", "", "", "", Deadline, place);

    static Question ToOwner(string what = "Ship it?") =>
        new("intake-1", "opus", null, true, what, "it ships", "it stays", "the run's row", "read from the diff", Deadline, "machine/ws/repo");

    static void Cast(Scratch s, params string[] rows) =>
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), "{\"roles\":[" + string.Join(",", rows) + "]}");

    static string Row(string role, string place, string agent = "claude") => $$"""{"role":"{{role}}","place":"{{place}}","agent":"{{agent}}","account":"any"}""";

    static async Task<Row> TheRow(Work work, QuestionId id) => (await Rows.Of(work, "question", 1))[$"question/{id.Value}"];

    static async Task<QuestionAnswer> First(Work work, string asker)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await foreach (var answered in work.Answers(asker, cts.Token)) return answered;
        throw new InvalidOperationException("no answer came");
    }

    static async Task<WorkRefusedException> Refused(Func<Task> act) => await Assert.ThrowsAsync<WorkRefusedException>(act);

    [Fact]
    public async Task A_question_to_a_role_reaches_its_holder_and_the_answer_reaches_the_asker()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine", "claude-sonnet"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(), Ct);
        var row = await TheRow(work, id);
        Assert.Equal((RowState.Waiting, "reader"), (row.State, row.WaitsOn!.Words!.Args!["role"]));
        Assert.Empty(row.Acts);

        await work.AnswerAsync(id, Outcome.Pass, "sound", Holder, Ct);
        var answered = await First(work, "builder-1");
        Assert.Equal((id, Outcome.Pass, "sound", "reader-1", "claude-sonnet"), (answered.Id, answered.Outcome, answered.Words, answered.By, answered.Tier));
        Assert.Equal(RowState.Done, (await TheRow(work, id)).State);
    }

    [Fact]
    public async Task A_vacant_role_passes_the_question_up_its_line()
    {
        using var s = new Scratch();
        Cast(s, Row("supervisor", "machine/ws", "claude-opus"), Row("supervisor", "machine", "other"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(), Ct);

        var waits = (await TheRow(work, id)).WaitsOn!.Words!;
        Assert.Equal("supervisor", waits.Args!["role"]);
        await work.AnswerAsync(id, Outcome.Refused, "no", Holder, Ct);
        Assert.Equal("claude-opus", (await First(work, "builder-1")).Tier);   // the workspace's, before the machine's
    }

    [Fact]
    public async Task Nobody_at_all_is_one_notice_with_the_whole_story_and_a_restart_does_not_repeat_it()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine/other"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(), Ct);
        var row = await TheRow(work, id);
        Assert.Equal((RowState.NeedsYou, "work.exit.detail"), (row.State, row.Detail!.Words!.Key));
        var tried = row.Detail.Words.Args!["tried"];
        Assert.All(new[] { "reader at machine/ws/repo", "supervisor at machine/ws", "supervisor at machine" }, step => Assert.Contains(step, tried));
        Assert.Equal(["yes", "no"], row.Acts.Select(a => a.Verb));

        var restarted = s.Work();
        Assert.Equal(id, await restarted.AskAsync(ToRole(), Ct));
    }

    [Theory]
    [InlineData("what")]
    [InlineData("if yes")]
    [InlineData("if no")]
    [InlineData("where to look")]
    [InlineData("how known")]
    [InlineData("asker")]
    [InlineData("model")]
    public void A_question_to_the_owner_is_refused_at_construction_unless_it_carries_each_field(string missing)
    {
        string Say(string field) => field == missing ? " " : "words";
        var refused = Assert.Throws<WorkRefusedException>(() => new Question(Say("asker"), Say("model"), null, true, Say("what"), Say("if yes"),
            Say("if no"), Say("where to look"), Say("how known"), Deadline, "machine"));
        Assert.Equal(missing, refused.Reason.Args!["field"]);
    }

    [Fact]
    public async Task The_owners_question_is_a_needs_you_row_and_a_press_of_yes_answers_it_as_the_owner()
    {
        using var s = new Scratch();
        var work = s.Work();
        var id = await work.AskAsync(ToOwner(), Ct);

        var row = await TheRow(work, id);
        Assert.Equal((RowState.NeedsYou, Deadline), (row.State, row.Deadline));
        Assert.Equal(["yes", "no"], row.Acts.Select(a => a.Verb));
        Assert.Contains("it ships", row.Detail!.Words!.Args!["ifYes"]);

        var pressed = await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(row.Id, "yes", null), Ct);
        Assert.Equal(RowState.Done, pressed.Row!.State);
        var answered = await First(work, "intake-1");
        Assert.Equal((Outcome.Pass, "owner"), (answered.Outcome, answered.Tier));
    }

    [Fact]
    public async Task An_answer_by_the_asker_or_its_lineage_is_refused_as_own_work_and_the_owners_question_wants_the_owners_channel()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var id = await work.AskAsync(ToRole(), Ct);

        foreach (var channel in new[] { new Channel(Door.SessionKey, "builder-1"), new Channel(Door.SessionKey, "helper-9", ["builder-1"]) })
            Assert.Equal("work.refused.own-work", (await Refused(() => work.AnswerAsync(id, Outcome.Pass, "mine", channel, Ct))).Reason.Key);

        var owners = await work.AskAsync(ToOwner(), Ct);
        Assert.Equal("work.refused.owner-only", (await Refused(() => work.AnswerAsync(owners, Outcome.Pass, "no", Holder, Ct))).Reason.Key);

        await work.AnswerAsync(id, Outcome.Pass, "fine", Holder, Ct);
        Assert.Equal("work.refused.answered", (await Refused(() => work.AnswerAsync(id, Outcome.Red, "again", Holder, Ct))).Reason.Key);
    }

    [Theory]
    [InlineData(Outcome.Pass)]
    [InlineData(Outcome.Red)]
    [InlineData(Outcome.Refused)]
    [InlineData(Outcome.TimedOut)]
    [InlineData(Outcome.Broken)]
    public async Task Each_of_the_five_outcomes_reaches_the_asker(Outcome outcome)
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var id = await work.AskAsync(ToRole(), Ct);
        var other = await work.AskAsync(ToRole(asker: "builder-2"), Ct);

        await work.AnswerAsync(id, outcome, "because", Holder, Ct);

        var answered = await First(work, "builder-1");
        Assert.Equal((id, outcome), (answered.Id, answered.Outcome));
        await work.AnswerAsync(other, Outcome.Pass, "x", Holder, Ct);
        Assert.Equal(other, (await First(work, "builder-2")).Id);   // never another asker's
    }
}
