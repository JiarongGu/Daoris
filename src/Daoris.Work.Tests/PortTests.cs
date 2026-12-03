using Daoris.Access;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class PortTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static void Cast(Scratch s, string role, string place) =>
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), $$"""{"roles":[{"role":"{{role}}","place":"{{place}}","agent":"claude","account":"any"}]}""");

    /// <summary>The places of a composition that knows the run's makers: one agent, the tests' asker. A check of a run with none known is the owner's.</summary>
    static Places Made(Work work, Func<RepoId, string>? of = null) => new(of, _ => [work.Asker().Id]);

    static string Id(Daoris.Kernel.Rows.Row row) => row.Id["question/".Length..];

    [Fact]
    public async Task Deliverys_requirement_reaches_the_holder_of_its_role_and_one_nobody_holds_waits_vacant_for_its_exit()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = new Answerers(work, Made(work), new FakeClock());
        Cast(s, "permissions", "machine");   // a casting that names no reader (a fresh home casts one)
        var vacant = await answerers.AskAsync(new RunId("r1"), new RepoId("r"), "c0", "reader", "no answerer is ready", Ct);   // asked all the same: the vacancy carries it
        Assert.Equal("work.waits.vacant", (await Rows.Of(work, "question", 1))[$"question/{vacant}"].WaitsOn!.Words!.Key);
        Assert.True(work.QuestionOf(vacant!) is { } q && q.Asked.Deadline > q.VacantUntil);   // its exit reaches the owner before its deadline

        Cast(s, "reader", "machine");
        var id = new QuestionId((await answerers.AskAsync(new RunId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct))!);
        var asked = answerers.AnsweredAsync(id.Value, Ct);
        await work.BindAsync(id);
        await work.AnswerAsync(id, Outcome.Red, "a gap in the tests", work.Holder(), Ct);

        Assert.Equal(new HolderAnswer(Outcome.Red, "a gap in the tests", work.Holder().Id), await asked);   // and who answered it
    }

    [Fact]
    public async Task An_answer_given_while_nobody_waited_is_read_by_the_next_ask_of_the_same_question_and_once_taken_the_next_ask_is_a_new_question()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        var answerers = new Answerers(work, Made(work), new FakeClock());
        var first = (await answerers.AskAsync(new RunId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct))!;
        await work.BindAsync(new QuestionId(first));
        await work.AnswerAsync(new QuestionId(first), Outcome.Red, "a gap in the tests", work.Holder(), Ct);   // nobody awaits it

        Assert.Equal(first, await answerers.AskAsync(new RunId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct));
        Assert.NotEqual(first, await answerers.AskAsync(new RunId("r1"), new RepoId("r"), "c2", "reader", "no answerer is ready", Ct));   // the next candidate's is its own
        Assert.Equal(new HolderAnswer(Outcome.Red, "a gap in the tests", work.Holder().Id), await answerers.AnsweredAsync(first, Ct));
        await answerers.TakeAsync(new RunId("r1"), first, Ct);
        Assert.NotEqual(first, await answerers.AskAsync(new RunId("r1"), new RepoId("r"), "c1", "reader", "asked again after the fix", Ct));   // the answer was taken: a new question
    }

    [Fact]
    public async Task Deliverys_question_is_asked_as_the_runs_own_actor_never_as_works_and_an_actor_this_home_never_minted_asks_nothing()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        await new Answerers(work, Made(work), new FakeClock()).AskAsync(new RunId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct);

        var asker = work.Actors.Get(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Actor)!;
        Assert.Equal((ActorKind.Job, "delivery", "r1"), (asker.Kind, asker.Role, asker.Line));
        var question = new Question("delivery:r2", "none", "reader", false, "Sound?", "", "", "", "", DateTimeOffset.UtcNow.AddHours(1), "r2");
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AskAsync(question, asker with { Id = "actor-forged" }, Ct));
        Assert.Equal("work.refused.actor", refused.Reason.Key);
    }

    [Fact]
    public async Task A_landing_a_rule_of_the_builder_role_makes_the_owners_is_asked_of_the_owner_the_question_carrying_the_role_so_its_recheck_reads_the_same_call_and_a_recheck_is_one_decided_fact()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = new Answerers(work, Made(work, r => $"machine/ws/{r.Value}"));
        await work.Access.SetAsync(new Rule("builder", "land", null, "machine/ws/gamma", null, Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);
        Assert.Equal("owner", answerers.Reviewer(new RepoId("gamma"), "main", ["a.cs"], once: "r9/c9"));
        Assert.Equal("owner", answerers.Reviewer(new RepoId("gamma"), "main", ["a.cs"], once: "r9/c9"));   // a recheck, a retry
        Assert.Equal(1, Directory.GetFiles(s.Path, "decided.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Count(l => l.Contains("\"type\":\"decided\"")));
        var asked = work.QuestionOf((await answerers.AskAsync(new RunId("r9"), new RepoId("gamma"), "c9c9c9c", "owner", "no answerer is ready", Ct))!)!;   // the re-check at the question: not refused as no owner's
        Assert.Equal(("builder", true), (asked.Asked.Principal, asked.Asked.ToOwner));
    }

    [Fact]
    public async Task A_landing_is_the_owners_where_the_policy_says_so_and_only_there_and_their_requirement_is_put_to_them_at_once()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = new Answerers(work, Made(work, r => $"machine/ws/{r.Value}"));
        Assert.Null(answerers.Reviewer(new RepoId("alpha"), "main", ["a.cs"]));

        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/alpha", null, Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);

        Assert.Equal(("owner", null), (answerers.Reviewer(new RepoId("alpha"), "main", ["a.cs"]), answerers.Reviewer(new RepoId("beta"), "main", ["a.cs"])));
        await work.Access.SetAsync(new Rule("builder", "land", null, "machine/ws/beta", null, Effect.Deny, null, default, ""), work.Actors.Owner, Ct);   // a rule of a role for a landing, and a deny
        Assert.Equal(IAnswerers.Denied, answerers.Reviewer(new RepoId("beta"), "main", ["a.cs"], once: "r1/c1"));
        Assert.Equal(IAnswerers.Denied, answerers.Reviewer(new RepoId("beta"), "main", ["a.cs"], once: "r1/c1"));   // acted on again: the same decision
        Assert.Equal(1, Directory.GetFiles(s.Path, "decided.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Count(l => l.Contains("\"type\":\"decided\"")));
        await work.Access.RemoveAsync("builder", "land", null, "machine/ws/beta", null, work.Actors.Owner, Ct);
        var asked = work.QuestionOf((await answerers.AskAsync(new RunId("r1"), new RepoId("alpha"), "c0ffee1", "owner", "no answerer is ready", Ct))!)!;
        Assert.Equal(("owner", true, "land", "machine/ws/alpha"), (asked.Held, asked.Asked.ToOwner, asked.Asked.ActKind, asked.Asked.Place));   // never vacant for a day first
        Assert.Equal((false, true, "alpha c0ffee1"), (asked.Asked.What.Contains("no answerer"), asked.Asked.WhereToLook.Contains("line's session"), asked.Asked.Evidence));   // Delivery's own state is no words of the holder's; the owner decides on the candidate
        var card = (await Rows.Of(work, "question", 1)).Values.Single();
        Assert.Equal(("work.kind.land", "work.land.detail", false), (card.Title.Words!.Key, card.Detail!.Words!.Key, System.Text.Json.JsonSerializer.Serialize(card).Contains("lands on the line")));   // the card in the catalogue's words
        var (decided, reviewed) = (work.QuestionOf((await answerers.AskAsync(new RunId("r2"), new RepoId("alpha"), "c0ffee2", "supervisor", "it still conflicts", Ct, "sent back", "stops", IAnswerers.Land))!)!, work.QuestionOf((await answerers.AskAsync(new RunId("r3"), new RepoId("alpha"), "c0ffee3", "reader", "no answerer is ready", Ct))!)!);
        Assert.Equal(("land", "alpha c0ffee2", "change.check"), (decided.Asked.ActKind, decided.Asked.Evidence, reviewed.Asked.ActKind));   // only the landing decision Delivery puts to a role is a landing's; a requirement passed up is a check
    }

    [Fact]
    public async Task A_review_statement_on_a_landing_names_its_role_and_a_check_of_a_run_whose_makers_are_unknown_is_the_owners_never_a_holders()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        var maker = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder", Agent: "claude-code"));
        var places = new Places(OfRepo: r => $"machine/ws/{r.Value}", MakersOfRun: run => run.Value == "r1" ? [maker.Id] : run.Value == "r2" ? [maker.Id, "actor-forgotten"] : []);
        var answerers = new Answerers(work, places);
        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/alpha", null, Effect.Ask, "supervisor", default, ""), work.Actors.Owner, Ct);
        Assert.Equal(("supervisor", null), (answerers.Reviewer(new RepoId("alpha"), "main", ["a.cs"]), answerers.Reviewer(new RepoId("beta"), "main", ["a.cs"])));

        var held = work.QuestionOf((await answerers.AskAsync(new RunId("r1"), new RepoId("alpha"), "c1", "reader", "why", Ct))!)!;
        var gone = work.QuestionOf((await answerers.AskAsync(new RunId("r2"), new RepoId("alpha"), "c1", "reader", "why", Ct))!)!;   // one of its makers cannot be read: no waiting a turn per holder
        var none = work.QuestionOf((await answerers.AskAsync(new RunId("r3"), new RepoId("alpha"), "c1", "reader", "why", Ct))!)!;   // its line is gone
        Assert.Equal(("role", "vacant", "vacant", "change.check", "separation"), (held.Held, gone.Held, none.Held, none.Asked.ActKind, Assert.Single(none.Tried).Reason));   // vacant, and the owner's at its exit, never a holder's
    }

    [Fact]
    public async Task A_landing_card_says_it_names_files_only_where_the_deciding_row_has_paths()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = new Answerers(work, Made(work, r => $"machine/ws/{r.Value}"));
        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/alpha", ["a.cs"], Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);
        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/beta", null, Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);
        await answerers.AskAsync(new RunId("r1"), new RepoId("alpha"), "c0ffee1", "owner", "", Ct, paths: ["a.cs"]);
        await answerers.AskAsync(new RunId("r2"), new RepoId("beta"), "c0ffee2", "owner", "", Ct, paths: ["a.cs"]);
        var cards = await Rows.Of(work, "question", 4);
        Assert.Equal(["work.land.detail", "work.land.detail.paths"], cards.Values.Where(c => c.Kind == "question").Select(c => c.Detail!.Words!.Key).Order());
    }

    [Fact]
    public async Task A_lines_ask_after_the_supervisor_answered_its_last_is_a_new_question_since_a_line_reads_no_answer()
    {
        using var s = new Scratch();
        Cast(s, "supervisor", "machine");
        var work = s.Work();
        var supervision = new SupervisorQuestions(work, clock: new FakeClock());
        await supervision.AskAsync("builder", "l1", "two turns, no commit", Ct);
        var first = new QuestionId(Id((await Rows.Of(work, "question", 1)).Values.Single()));
        await work.BindAsync(first);
        await work.AnswerAsync(first, Outcome.Pass, "noted", work.Holder(), Ct);
        await supervision.AskAsync("builder", "l1", "the provider kept failing", Ct);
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

        Assert.NotNull(await supervision.AskAsync("builder", quest.Value, "two turns, no commit", Ct));
        Assert.Null(await supervision.AskAsync("builder", "no-such-line", "two turns, no commit", Ct));   // a line of no quest here stands at the machine
    }

    [Fact]
    public async Task A_line_asks_the_supervisor_only_when_someone_holds_it_and_its_builder_never_answers_for_it()
    {
        using var s = new Scratch();
        var work = s.Work();
        var builder = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
        var supervision = new SupervisorQuestions(work, clock: new FakeClock(), makersOf: _ => [builder.Id]);
        Assert.Null(await supervision.AskAsync("builder", "l1", "two turns, no commit", Ct));
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), """{"roles":[],"vacancyHours":0}""");   // a vacancy whose exit comes at once
        var told = await supervision.TellAsync("builder", "l1", "the gate names a file this change removes", Ct);   // a builder's say waits on no holder: its exit is the owner's card
        var (said, card) = (await Rows.Of(work, "question", 3), $"question/{told}");   // the card, who was tried, and the words; the exit's lead, then what was tried
        Assert.Equal((Daoris.Kernel.Rows.RowState.NeedsYou, "work.kind.line.say", "work.say.exit", true, Daoris.Kernel.Rows.Shape.Card, 2, "the gate names a file this change removes"),
            (said[card].State, said[card].Title.Words!.Key, said[card].Detail!.Words!.Key, said[card].Detail!.Words!.Times!.ContainsKey("since"), said[card].Shape, said[card].Acts.Count, said[$"evidence/{told}"].Title.Authored));
        Cast(s, "supervisor", "machine");
        var id = new QuestionId((await supervision.AskAsync("builder", "l1", "two turns, no commit", Ct))!);
        var talk = await supervision.TellAsync("builder", "l1", "and another thing", Ct) is var held ? (await Rows.Of(work, "question", 6))[$"question/{held}"] : null!;   // while a supervisor holds it, it is agents' talk
        Assert.Equal((Daoris.Kernel.Rows.Shape.Fold, null, "work.kind.line.say"), (talk.Shape, talk.Detail, talk.Title.Words!.Key));
        Assert.Equal("role.supervisor", (await Rows.Of(work, "request", 2)).Values.First().WaitsOn!.Words!.Parts!["who"].Parts!["role"].Key);   // its request says who answers
        await work.BindHolderAsync(id, builder.Id, work.Unanswered().Single(q => q.Id == id.Value).Holder!, Ct);   // even a maker bound as the holder
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AnswerAsync(id, Outcome.Pass, "fine", builder, Ct));
        Assert.Equal("work.refused.own-work", refused.Reason.Key);
    }
}
