using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class QuestionTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly DateTimeOffset Deadline = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    static Question ToRole(string role = "reader", string place = "machine/ws/repo", string asker = "builder-1", string what = "Is this change sound?") =>
        new(asker, "sonnet", role, false, what, "", "", "", "", Deadline, "run-1") { Place = place };

    static Question ToOwner(string what = "Rewrite history?", string? act = "history.rewrite") =>
        new("intake-1", "opus", null, true, what, "it ships", "it stays", "the run's row", "read from the diff", Deadline, "run-1") { Place = "machine/ws/repo", ActKind = act };

    static void Cast(Scratch s, params string[] rows) =>
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), "{\"vacancyHours\":0,\"roles\":[" + string.Join(",", rows) + "]}");   // no wait: a vacant role is the exit at once, but for the test of the wait

    static string Row(string role, string place, string agent = "claude") => $$"""{"role":"{{role}}","place":"{{place}}","agent":"{{agent}}","account":"any"}""";

    static async Task<Row> TheRow(Work work, QuestionId id) => (await Rows.Of(work, "question", 1))[$"question/{id.Value}"];

    static async Task<string> Refusal(Func<Task> act) => (await Assert.ThrowsAsync<WorkRefusedException>(act)).Reason.Key;

    /// <summary>A role question asked and its holder session started for it.</summary>
    static async Task<QuestionId> Held(Work work, Question question, string session = "reader-1")
    {
        var id = await work.AskAsync(question, Ct);
        await work.BindAsync(id, session);
        return id;
    }

    [Fact]
    public async Task A_question_to_a_role_reaches_its_holder_and_the_answer_reaches_the_asker_with_the_tier_its_session_reports()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine", "claude-sonnet"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(), Ct);
        var row = await TheRow(work, id);
        Assert.Equal((RowState.Waiting, "reader"), (row.State, row.WaitsOn!.Words!.Parts!["who"].Args!["role"]));
        Assert.Empty(row.Acts);
        Assert.Equal(Shape.Card, row.Shape);   // a question is drawn as the decision card, said by its source
        Assert.Equal(ToRole().Subject, row.Subject);   // and names what it is about, so it stands on that line

        await work.BindAsync(id, "reader-1");
        await work.AnswerAsync(id, Outcome.Pass, "sound", work.Holder(), Ct, "sonnet-4");
        var answered = await work.Answer(id);
        Assert.Equal((id, Outcome.Pass, "sound", work.Holder().Id, "sonnet-4"), (answered.Id, answered.Outcome, answered.Words, answered.By, answered.Tier));
        Assert.Equal(RowState.Done, (await TheRow(work, id)).State);
    }

    [Fact]
    public async Task A_vacant_role_passes_the_question_up_its_line_and_the_places_are_normalized()
    {
        using var s = new Scratch();
        Cast(s, Row("supervisor", "ws/", "a"), Row("supervisor", "machine", "b"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(place: "/ws//repo"), Ct);

        Assert.Equal("supervisor", (await TheRow(work, id)).WaitsOn!.Words!.Parts!["who"].Args!["role"]);
        await work.BindAsync(id, "reader-1");
        await work.AnswerAsync(id, Outcome.Refused, "no", work.Holder(), Ct);
        Assert.Equal(work.Holder().Id, (await work.Answer(id)).By);
    }

    [Fact]
    public async Task Nobody_at_all_is_one_notice_with_the_whole_story_and_a_restart_or_other_words_do_not_repeat_it()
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

        Assert.Equal(id, await s.Work().AskAsync(ToRole(what: "the same wait, said otherwise"), Ct));
    }

    [Theory]
    [InlineData("""{"role":"reader","place":"machine","agent":"claude"}""")]                              // no account
    [InlineData("""{"role":"reader","place":"machine","agent":"claude","account":"any","tier":"x"}""")]    // an unknown field
    public async Task A_cast_row_with_a_missing_or_unknown_field_makes_the_whole_table_unreadable_and_every_role_vacant(string bad)
    {
        using var s = new Scratch();
        Cast(s, Row("supervisor", "machine"), bad);

        var row = await TheRow(s.Work(), await s.Work().AskAsync(ToRole(), Ct));

        Assert.Equal(RowState.NeedsYou, row.State);
        Assert.Contains("cannot be read", row.Detail!.Words!.Args!["tried"]);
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
        var answered = await work.Answer(id);
        Assert.Equal((Outcome.Pass, "owner"), (answered.Outcome, answered.Tier));
    }

    [Fact]
    public async Task A_question_reaches_the_owner_only_for_an_act_the_judge_classes_owner()
    {
        using var s = new Scratch();
        var work = s.Work();
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: null), Ct)));
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: "line.land"), Ct)));   // the seed passes it
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: "made.up"), Ct)));    // unknown kinds read owner, but are no act
        await work.AskAsync(ToOwner(act: "data.delete"), Ct);
    }

    [Fact]
    public async Task An_act_nothing_could_class_is_the_permissions_roles_by_its_own_kind_never_the_owners()
    {
        using var s = new Scratch();
        var work = s.Work();
        var verdict = work.Judge(new Act("unclassed", "machine/ws/repo", "line:l1", []));
        Assert.Equal((Class.Role, "permissions", "machine unclassed"), (verdict.Class, verdict.Role, verdict.Rule));   // a kind the table knows, not an unknown one
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: "unclassed"), Ct)));   // no question to the owner may name it
    }

    [Fact]
    public async Task A_permissions_question_goes_to_the_default_holder_in_a_fresh_home_and_walks_up_to_the_final_exit_where_none_is_cast()
    {
        using var fresh = new Scratch();
        var work = fresh.Work();
        var held = await work.AskAsync(ToRole("permissions"), Ct);
        Assert.Equal(RowState.Waiting, (await TheRow(work, held)).State);   // the machine's Claude holds it: nothing waits on the owner

        using var bare = new Scratch();
        Cast(bare, Row("reader", "machine"));
        var other = bare.Work();
        var exit = await other.AskAsync(ToRole("permissions"), Ct);
        Assert.Equal(RowState.NeedsYou, (await TheRow(other, exit)).State);   // no holder and no supervisor: the exit
    }

    [Fact]
    public void A_fresh_homes_casting_names_the_sol_model_for_every_codex_row()
    {
        using var fresh = new Scratch();

        var rows = new Casting(fresh.Path).Read().Rows.Where(r => r.Agent == "codex-acp").ToList();

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal("gpt-6.2-sol", r.Model));
    }

    [Fact]
    public async Task Only_the_actor_started_for_a_role_question_answers_it_and_never_a_family_of_its_asker_or_makers()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var asker = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));
        var maker = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));
        var id = await work.AskAsync(ToRole() with { Makers = [maker.Id] }, asker, Ct);

        Assert.Equal("work.refused.unbound", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "x", work.Holder(), Ct)));   // nobody was started yet
        await work.BindAsync(id);
        Assert.Equal("work.refused.unbound", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "x", Actor.Anonymous, Ct)));
        Assert.Equal("work.refused.unbound", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "x", work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope()), Ct)));
        var helper = work.Actors.Mint(ActorKind.Agent, maker, true, new ActorScope("helper"));   // inherits the maker's family
        foreach (var by in new[] { asker, maker, helper })
            Assert.Equal("work.refused.own-work", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "mine", by, Ct)));

        await work.AnswerAsync(id, Outcome.Pass, "fine", work.Holder(), Ct);
        Assert.Equal("work.refused.answered", await Refusal(() => work.AnswerAsync(id, Outcome.Red, "again", work.Holder(), Ct)));
    }

    [Fact]
    public async Task A_maker_this_home_never_minted_cannot_be_checked_so_no_holder_answers_for_it()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var id = await work.AskAsync(ToRole() with { Makers = ["session-of-nobody"] }, Ct);
        await work.BindAsync(id);

        Assert.Equal("work.refused.own-work", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "x", work.Holder(), Ct)));
    }

    [Fact]
    public async Task The_owners_question_takes_only_the_owners_channel()
    {
        using var s = new Scratch();
        var work = s.Work();
        var id = await work.AskAsync(ToOwner(), Ct);
        Assert.Equal("work.refused.owner-only", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "no", work.Holder(), Ct)));
        await work.AnswerAsync(id, Outcome.Refused, "no", work.Actors.Owner, Ct);
        Assert.Equal(Outcome.Refused, (await work.Answer(id)).Outcome);
    }

    [Theory]
    [InlineData(Outcome.Pass)]
    [InlineData(Outcome.Red)]
    [InlineData(Outcome.Refused)]
    [InlineData(Outcome.TimedOut)]
    [InlineData(Outcome.Broken)]
    public async Task Each_of_the_five_outcomes_reaches_the_asker_of_that_question(Outcome outcome)
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var id = await Held(work, ToRole());
        var other = await Held(work, ToRole(asker: "builder-2"));

        await work.AnswerAsync(id, outcome, "because", work.Holder(), Ct);
        await work.AnswerAsync(other, Outcome.Pass, "x", work.Holder(), Ct);

        Assert.Equal((id, outcome, "because"), ((await work.Answer(id)).Id, (await work.Answer(id)).Outcome, (await work.Answer(id)).Words));
    }

    [Fact]
    public async Task A_questions_facts_and_the_bus_items_opened_for_it_carry_one_correlation_its_asked_facts_own()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine/ws"), Row("supervisor", "machine"));
        var work = s.Work();
        var id = await work.AskAsync(ToRole(), Ct);
        await work.MoveUpAsync(id, work.Unanswered().Single().Holder!, "the reader could not start", Ct);   // a second request, to the supervisor
        await work.BindAsync(id);
        await work.AnswerAsync(id, Outcome.Pass, "sound", work.Holder(), Ct);
        await work.TakeAnswerAsync(id, work.Asker(), Ct);

        var thread = work.Bus.Journal().Where(p => p.Subject == id.Value).ToList();
        var asked = thread.Single(p => p.Kind == "question.asked@1");
        Assert.Equal(2, thread.Count(p => p.Kind == "request.opened@1"));
        Assert.All(thread, p => Assert.Equal($"{asked.Unit}/{asked.Stream}/{asked.Seq}", p.Correlation));
    }

    [Fact]
    public async Task A_question_its_asker_takes_before_it_is_answered_is_withdrawn_its_holder_released_none_may_answer_it_and_the_next_ask_is_new()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var id = await Held(work, ToRole());
        var request = work.QuestionOf(id.Value)!.Request!;

        Assert.True(await work.TakeAnswerAsync(id, work.Asker(), Ct));   // the asker needs it no more: a later candidate stands in its work's place

        Assert.Equal("work.refused.answered", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "late", work.Holder(), Ct)));
        Assert.Empty(work.Unanswered());
        Assert.NotNull(work.Bus.Request(request)!.End);
        Assert.Equal(Outcome.Refused, (await work.AnsweredAsync(id, Ct).WaitAsync(TimeSpan.FromSeconds(10))).Outcome);   // a wait on it ends
        Assert.Equal((RowState.Off, null), ((await TheRow(work, id)).State, (await TheRow(work, id)).WaitsOn));
        Assert.NotEqual(id, await work.AskAsync(ToRole(), Ct));
    }

    [Fact]
    public async Task An_exit_questions_row_version_only_rises_as_it_is_answered_and_its_answer_taken()
    {
        using var s = new Scratch();
        Cast(s);   // nobody holds the role and nothing is waited: the exit at once
        var work = s.Work();
        var id = await work.AskAsync(ToRole(), Ct);
        var asked = (await TheRow(work, id)).Version;
        await work.AnswerAsync(id, Outcome.Pass, "fine", work.Actors.Owner, Ct);
        var answered = (await TheRow(work, id)).Version;
        await work.TakeAnswerAsync(id, work.Asker(), Ct);

        Assert.True(asked < answered && answered < (await TheRow(work, id)).Version);   // a view never takes the taken row for an older one
    }

    [Fact]
    public async Task A_question_past_its_deadline_reaches_its_waiting_asker_as_timed_out_by_its_timer()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var life = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var bus = work.Bus.RunAsync(life.Token);
        var id = await work.AskAsync(ToRole(), Ct);
        var waiting = work.AnsweredAsync(id, life.Token);

        clock.Now = Deadline.AddMinutes(1);

        var answered = await waiting.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal((id, Outcome.TimedOut), (answered.Id, answered.Outcome));
        life.Cancel();
        await bus;
    }

    [Fact]
    public async Task A_vacant_role_reaches_the_final_exit_at_the_questions_own_deadline_when_that_comes_before_its_vacancy_hours()
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), """{"vacancyHours":24,"roles":[]}""");
        var clock = new FakeClock();
        var work = s.Work(clock);

        var id = await work.AskAsync(ToRole() with { Deadline = clock.Now.AddMinutes(10) }, Ct);
        clock.Now += TimeSpan.FromMinutes(9);
        Assert.Equal(RowState.Waiting, (await TheRow(work, id)).State);
        clock.Now += TimeSpan.FromMinutes(2);

        Assert.Equal(RowState.NeedsYou, (await TheRow(work, id)).State);
    }

    [Fact]
    public async Task A_vacant_role_reaches_the_final_exit_only_after_its_vacancy_hours_counted_from_when_it_became_vacant_and_a_restart_keeps_the_count()
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), """{"vacancyHours":2,"roles":[]}""");
        var clock = new FakeClock();
        var work = s.Work(clock);

        var id = await work.AskAsync(ToRole(), Ct);
        var row = await TheRow(work, id);
        Assert.Equal(RowState.Waiting, row.State);   // vacant: a wait an agent holds, never the owner's yet
        Assert.Empty(row.Acts);

        clock.Now += TimeSpan.FromMinutes(119);
        var restarted = s.Work(clock);   // a restart, still within the two hours
        Assert.Equal(RowState.Waiting, (await TheRow(restarted, id)).State);
        using var life = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var bus = restarted.Bus.RunAsync(life.Token);
        var watched = restarted.Rows.Single(r => r.Kind == "question").Watch(life.Token).GetAsyncEnumerator(life.Token);
        while (await watched.MoveNextAsync() && watched.Current is not Upserted { Row.State: RowState.Waiting }) { }
        clock.Now += TimeSpan.FromMinutes(2);

        while (await watched.MoveNextAsync() && watched.Current is not Upserted { Row.State: RowState.NeedsYou }) { }   // the vacancy's timer tells the watcher
        Assert.Equal(RowState.NeedsYou, ((Upserted)watched.Current).Row.State);
        life.Cancel();
        await bus;
        foreach (var reader in new[] { work, s.Work(clock) })
        {
            row = await TheRow(reader, id);
            Assert.Equal((RowState.NeedsYou, "work.exit.detail"), (row.State, row.Detail!.Words!.Key));
            Assert.Equal(["yes", "no"], row.Acts.Select(a => a.Verb));
        }
    }
}
