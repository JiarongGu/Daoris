using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class PortTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static void Cast(Scratch s, string role, string place) =>
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), $$"""{"roles":[{"role":"{{role}}","place":"{{place}}","agent":"claude","account":"any"}]}""");

    static string Id(Daoris.Kernel.Rows.Row row) => row.Id["question/".Length..];

    [Fact]
    public async Task Deliverys_requirement_reaches_the_holder_of_its_role_and_nobody_holding_it_is_null()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = new Answerers(work, clock: new FakeClock());
        Cast(s, "permissions", "machine");   // a casting that names no reader (a fresh home casts one)
        Assert.Null(await answerers.HolderAsync(new RunId("r1"), "reader", "no answerer is ready", Ct));

        Cast(s, "reader", "machine");
        var asked = answerers.HolderAsync(new RunId("r1"), "reader", "no answerer is ready", Ct);
        var id = new QuestionId(Id((await Rows.Of(work, "question", 1)).Values.Single()));
        await work.BindAsync(id);
        await work.AnswerAsync(id, Outcome.Red, "a gap in the tests", work.Holder(), Ct);

        Assert.Equal(new HolderAnswer(Outcome.Red, "a gap in the tests"), await asked);
    }

    [Fact]
    public async Task An_answer_given_after_deliverys_wait_was_cancelled_is_read_by_its_next_ask_and_once_taken_the_next_ask_is_a_new_question()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        var answerers = new Answerers(work, clock: new FakeClock());
        using (var look = new CancellationTokenSource())
        {
            var asking = answerers.HolderAsync(new RunId("r1"), "reader", "no answerer is ready", look.Token);
            var id = new QuestionId(Id((await Rows.Of(work, "question", 1)).Values.Single()));
            look.Cancel();   // the look's stage bound ends the wait
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asking);
            await work.BindAsync(id);
            await work.AnswerAsync(id, Outcome.Red, "a gap in the tests", work.Holder(), Ct);   // nobody awaits it
        }

        var again = await answerers.HolderAsync(new RunId("r1"), "reader", "no answerer is ready", Ct).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(new HolderAnswer(Outcome.Red, "a gap in the tests"), again);
        Assert.Single(work.Bus.Journal(), p => p.Kind == "question.asked@1");

        using var next = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var asked = answerers.HolderAsync(new RunId("r1"), "reader", "asked again after the fix", next.Token);   // the answer was taken: a new question
        await Rows.Of(work, "question", 2);
        next.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
    }

    [Fact]
    public async Task Deliverys_question_is_asked_as_the_runs_own_actor_never_as_works_and_an_actor_this_home_never_minted_asks_nothing()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var asking = new Answerers(work, clock: new FakeClock()).HolderAsync(new RunId("r1"), "reader", "no answerer is ready", stop.Token);
        await Rows.Of(work, "question", 1);

        var asker = work.Actors.Get(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Actor)!;
        Assert.Equal((ActorKind.Job, "delivery", "r1"), (asker.Kind, asker.Role, asker.Line));
        var question = new Question("delivery:r2", "none", "reader", false, "Sound?", "", "", "", "", DateTimeOffset.UtcNow.AddHours(1), "r2");
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AskAsync(question, asker with { Id = "actor-forged" }, Ct));
        Assert.Equal("work.refused.actor", refused.Reason.Key);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asking);
    }

    [Fact]
    public async Task A_landing_is_the_owners_where_the_policy_says_so_and_only_there()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = new Answerers(work, new Places(OfRepo: r => $"machine/ws/{r.Value}"));
        Assert.False(answerers.NeedsOwner(new RepoId("alpha"), "main", ["a.cs"]));

        var proposal = await work.ProposeAsync([new("line.land", "machine/ws/alpha", "owner", null)], Ct);
        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);

        Assert.True(answerers.NeedsOwner(new RepoId("alpha"), "main", ["a.cs"]));
        Assert.False(answerers.NeedsOwner(new RepoId("beta"), "main", ["a.cs"]));
    }

    [Fact]
    public async Task A_lines_ask_after_the_supervisor_answered_its_last_is_a_new_question_since_a_line_reads_no_answer()
    {
        using var s = new Scratch();
        Cast(s, "supervisor", "machine");
        var work = s.Work();
        var supervision = new SupervisorQuestions(work, clock: new FakeClock());
        await supervision.AskAsync("build", "l1", "two turns, no commit", Ct);
        var first = new QuestionId(Id((await Rows.Of(work, "question", 1)).Values.Single()));
        await work.BindAsync(first);
        await work.AnswerAsync(first, Outcome.Pass, "noted", work.Holder(), Ct);

        await supervision.AskAsync("build", "l1", "the provider kept failing", Ct);

        Assert.Equal(2, work.Bus.Journal().Count(p => p.Kind == "question.asked@1"));
    }

    [Fact]
    public async Task A_line_asks_the_supervisor_cast_at_the_place_of_the_repository_its_quest_works_in()
    {
        using var s = new Scratch();
        Cast(s, "supervisor", "machine/r");
        var work = s.Work();
        var quest = await work.PublishAsync(await work.AskAsync("add a note", [], Ct), new RepoId("r"), "the note", "add it", Ct);
        var supervision = new SupervisorQuestions(work, new Places(OfRepo: r => $"machine/{r.Value}"), new FakeClock());

        Assert.True(await supervision.AskAsync("build", quest.Value, "two turns, no commit", Ct));
        Assert.False(await supervision.AskAsync("build", "no-such-line", "two turns, no commit", Ct));   // a line of no quest here stands at the machine
    }

    [Fact]
    public async Task A_line_asks_the_supervisor_only_when_someone_holds_it_and_its_builder_never_answers_for_it()
    {
        using var s = new Scratch();
        var work = s.Work();
        var builder = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));
        var supervision = new SupervisorQuestions(work, clock: new FakeClock(), makersOf: _ => [builder.Id]);
        Assert.False(await supervision.AskAsync("build", "l1", "two turns, no commit", Ct));

        Cast(s, "supervisor", "machine");
        Assert.True(await supervision.AskAsync("build", "l1", "two turns, no commit", Ct));
        var row = (await Rows.Of(work, "question", 1)).Values.Single();
        Assert.Equal("supervisor", row.WaitsOn!.Words!.Args!["role"]);

        var id = new QuestionId(Id(row));
        await work.BindHolderAsync(id, builder.Id, work.Unanswered().Single(q => q.Id == id.Value).Holder!, Ct);   // even a maker bound as the holder
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AnswerAsync(id, Outcome.Pass, "fine", builder, Ct));
        Assert.Equal("work.refused.own-work", refused.Reason.Key);
    }
}
