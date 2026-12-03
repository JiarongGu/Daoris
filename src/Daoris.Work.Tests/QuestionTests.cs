using Daoris.Access;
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

    static Question ToOwner(string what = "Force-push main?", string? act = Call.Run) =>
        new("intake-1", "opus", null, true, what, "it ships", "it stays", "the run's row", "read from the diff", Deadline, "run-1") { Place = "machine/ws/repo", ActKind = act };

    static void Cast(Scratch s, params string[] rows) =>
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), "{\"vacancyHours\":0,\"roles\":[" + string.Join(",", rows) + "]}");   // no wait: a vacant role is the exit at once, but for the test of the wait

    static string Row(string role, string place, string agent = "claude") => $$"""{"role":"{{role}}","place":"{{place}}","agent":"{{agent}}","account":"any"}""";

    static async Task<Row> TheRow(Work work, QuestionId id) => (await Rows.Of(work, "question", 1))[$"question/{id.Value}"];

    /// <summary>What the one open request says the question waits on.</summary>
    static async Task<Words> Waits(Work work) => (await Rows.Of(work, "request", 1)).Values.Single().WaitsOn!.Words!;

    static async Task<string> Refusal(Func<Task> act) => (await Assert.ThrowsAsync<WorkRefusedException>(act)).Reason.Key;

    /// <summary>A role question asked and its holder session started for it.</summary>
    static async Task<Asked> Held(Work work, Question question, string session = "reader-1")
    {
        var id = await work.AskAsync(question, Ct);
        await work.BindAsync(id, session);
        return id;
    }

    [Theory]
    [InlineData(Outcome.Pass)]
    [InlineData(Outcome.Red)]
    [InlineData(Outcome.Refused)]
    [InlineData(Outcome.TimedOut)]
    [InlineData(Outcome.Broken)]
    public async Task A_question_to_a_role_reaches_its_holder_and_each_of_the_five_outcomes_reaches_the_asker_with_the_tier_its_session_reports(Outcome outcome)
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine", "claude-sonnet"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(), Ct);
        var row = await TheRow(work, id);
        Assert.Equal((RowState.Waiting, "role.reader"), (row.State, (await Waits(work)).Parts!["who"].Parts!["role"].Key));
        Assert.Empty(row.Acts);
        Assert.Equal(Shape.Card, row.Shape);   // a question is drawn as the decision card, said by its source
        Assert.Equal(ToRole().Subject, row.Subject);   // and names what it is about, so it stands on that line

        await work.BindAsync(id, "reader-1");
        await work.AnswerAsync(await Held(work, ToRole(asker: "builder-2")), Outcome.Pass, "x", work.Holder(), Ct);   // another question's answer is its own
        await work.AnswerAsync(id, outcome, "sound", work.Holder(), Ct, "sonnet-4");
        var answered = await work.Answer(id);
        Assert.Equal((id, outcome, "sound", work.Holder().Id, "sonnet-4"), (answered.Id, answered.Outcome, answered.Words, answered.By, answered.Tier));
        Assert.NotEqual(RowState.Waiting, (await TheRow(work, id)).State);
    }

    [Fact]
    public async Task A_vacant_role_passes_the_question_to_the_supervisor_of_its_place_and_the_places_are_normalized()
    {
        using var s = new Scratch();
        Cast(s, Row("supervisor", "ws/", "a"), Row("supervisor", "machine", "b"));
        var work = s.Work();

        var id = await work.AskAsync(ToRole(place: "/ws//repo"), Ct);

        Assert.Equal("role.supervisor", (await Waits(work)).Parts!["who"].Parts!["role"].Key);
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
        var tried = (await Rows.Of(work, "question", 5)).Values.Where(r => r.Kind == "tried").Select(r => (r.Title.Words!.Key, r.Title.Words.Parts!["role"].Key, $"{r.Title.Words.Parts["place"].Key} {r.Title.Words.Parts["place"].Args?["name"]}".Trim()));
        Assert.Equal([("work.tried.unset", "role.reader", "place.named ws/repo"), ("work.tried.unset", "role.supervisor", "place.named ws/repo"), ("work.tried.unset", "role.supervisor", "place.named ws"), ("work.tried.unset", "role.supervisor", "place.machine")], tried);   // a workspace never reads as a repository
        Assert.Equal(["yes", "no"], row.Acts.Select(a => a.Verb));
        var again = s.Work();
        var (same, review) = (await again.AskAsync(ToRole(what: "the same wait, said otherwise"), Ct), await again.AskAsync(ToRole() with { ActKind = Reviews.Check, Subject = "run-2" }, Ct));
        Assert.Equal((id, (Words?)null, Outcome.Red), (same, (await again.Rows.Single(r => r.Kind == "question").PressAsync(new Press($"question/{review.Value}", "no", null, null, again.Actors.Owner), Ct)).Refusal, (await again.Answer(review)).Outcome));   // the owner's no to a review sends the change back, as its holder's NO does
    }

    [Theory]
    [InlineData(true)]   // the console
    [InlineData(false)]   // the window's card
    public async Task A_no_on_a_check_is_red_whoever_gives_it_and_through_whichever_channel(bool console)
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine/other"));   // nobody holds the role here: the exit is the owner's
        var work = s.Work();
        var id = await work.AskAsync(ToRole() with { ActKind = Reviews.Check, Subject = "run-2" }, Ct);

        if (console) await work.AnswerAsync(id, Outcome.Refused, "no", work.Actors.Owner, Ct);
        else Assert.Null((await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press($"question/{id.Value}", "no", null, null, work.Actors.Owner), Ct)).Refusal);

        Assert.Equal(Outcome.Red, (await work.Answer(id)).Outcome);
    }

    [Theory]
    [InlineData("""{"role":"reader","place":"machine","agent":"claude"}""")]                              // no account
    [InlineData("""{"role":"reader","place":"machine","agent":"claude","account":"any","tier":"x"}""")]    // an unknown field
    [InlineData("""{"role":"reader","place":"machine","agent":"claude","account":"any","mode":"restricted"}""")]   // a mode the harness has not
    public async Task A_cast_row_with_a_missing_or_unknown_field_or_value_makes_the_whole_table_unreadable_and_every_role_vacant(string bad)
    {
        using var s = new Scratch();
        Cast(s, Row("supervisor", "machine"), bad);

        var row = await TheRow(s.Work(), await s.Work().AskAsync(ToRole(), Ct));

        Assert.Equal(RowState.NeedsYou, row.State);
        Assert.Contains((await Rows.Of(s.Work(), "question", 2)).Values, r => r.Title.Words?.Key == "work.tried.unreadable");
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
    public async Task A_question_to_the_owner_is_answered_by_a_caller_holding_answer_and_a_rule_is_what_gives_it()
    {
        using var s = new Scratch();
        var work = s.Work();
        var id = await work.AskAsync(ToOwner(), Ct);
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AnswerAsync(id, Outcome.Pass, "go", work.Holder(), Ct));
        Assert.Equal(("work.refused.permission", Acts.Answer), (refused.Reason.Key, refused.Reason.Args!["act"]));
        await work.Access.SetAsync(new Rule("reader", Acts.Answer, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Owner, Ct);
        await work.AnswerAsync(id, Outcome.Pass, "go", work.Holder(), Ct);
        Assert.Equal(Outcome.Pass, (await work.Answer(id)).Outcome);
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
        Assert.Equal(("work.kind.run", false), (row.Title.Words!.Key, System.Text.Json.JsonSerializer.Serialize(row).Contains("it ships")));   // the asker's English is its holder's prompt's, never the owner's card
        Assert.Equal("work.refused.permission", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "no", work.Holder(), Ct)));   // it takes the owner's channel alone

        var pressed = await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(row.Id, "yes", null, null, work.Actors.Owner), Ct);   // through the owner's channel, which alone answers a card
        Assert.Equal(RowState.Done, pressed.Row!.State);
        var answered = await work.Answer(id);
        Assert.Equal((Outcome.Pass, null, null), (answered.Outcome, answered.Tier, pressed.Row!.Evidence.Tier));   // the owner is no model: their answer has no tier
    }

    [Fact]
    public async Task A_question_reaches_the_owner_only_for_an_act_the_judge_classes_owner()
    {
        using var s = new Scratch();
        var work = s.Work();
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: null), Ct)));
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: "land"), Ct)));   // the seed passes it
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: "made.up"), Ct)));    // unknown kinds read owner, but are no act
        var cut = await work.AskAsync(ToOwner() with { Evidence = new string('x', 70_000) }, Ct);
        var well = (await Rows.Of(work, "question", 2))[$"evidence/{cut.Value}"];
        Assert.Equal((65_536, "work.evidence.cut", "70000", "65536"), (well.Title.Authored!.Length, well.Detail!.Words!.Key, well.Detail.Words.Args!["length"], well.Detail.Words.Args["shown"]));   // past its bound, the card says how long it was
    }

    [Fact]
    public void A_subjects_earlier_questions_are_counted_once_a_change_so_asking_for_each_lines_count_reads_no_log()
    {
        using var s = new Scratch();
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var facts = Enumerable.Range(0, 300).SelectMany(i => new[] { new QuestionFact("asked", $"n{i}", $"k{i}", ToOwner() with { Subject = $"l{i % 4}/{i}" }, "owner"), new QuestionFact("opened", $"n{i}", Review: $"rq-{i}"),
            new QuestionFact("answered", $"n{i}", Outcome: Outcome.Pass, Words: "yes", By: "owner", Tier: "owner") });   // three hundred questions as the log holds them, about four lines
        File.WriteAllText(Path.Combine(s.Path, "questions.jsonl"), string.Concat(facts.Select((fact, n) => System.Text.Json.JsonSerializer.Serialize(new { seq = n + 1L, at = Deadline, fact }, web) + "\n")));
        var work = s.Work();
        var start = work.LogReads;   // the start's own reconcile read the log once
        Assert.Equal(220, Enumerable.Range(0, 5).Sum(l => work.QuestionsEarlier($"l{l}")));
        var reads = work.LogReads;
        Assert.Equal([55L, 55L, 55L, 55L, 0L], Enumerable.Range(0, 5).Select(l => work.QuestionsEarlier($"l{l}")));   // what a refresh of the lines asks, line by line
        Assert.Equal((1, 1), (reads - start, work.LogReads - start));
    }

    [Fact]
    public async Task An_act_the_policy_gives_a_role_is_that_roles_never_the_owners()
    {
        using var s = new Scratch();
        var work = s.Work();
        var decision = work.Access.Decide(Call.Of("ask.part", "machine/ws/repo", "line:l1"));
        Assert.Equal((Effect.Ask, "supervisor", "ask.part"), (decision.Effect, decision.Resolver, decision.Rule!.Act));   // an act the policy knows, not an unknown one
        Assert.Equal("work.refused.not-owners", await Refusal(() => work.AskAsync(ToOwner(act: "ask.part"), Ct)));   // no question to the owner may name it
    }

    [Fact]
    public async Task A_permissions_question_goes_to_the_default_holder_in_a_fresh_home_and_walks_up_to_the_final_exit_where_none_is_cast()
    {
        using var fresh = new Scratch();
        var work = fresh.Work();
        var held = await work.AskAsync(ToRole("permissions"), Ct);
        Assert.Equal(RowState.Waiting, (await TheRow(work, held)).State);   // the machine's Claude holds it: nothing waits on the owner
        var codex = new Casting(fresh.Path).Read().Rows.Where(r => r.Agent == "codex-acp").ToList();
        Assert.True(codex.Count > 0 && codex.All(r => r.Model == "gpt-6.2-sol"));   // every codex row of a fresh home names the sol model

        using var bare = new Scratch();
        Cast(bare, Row("reader", "machine"));
        var other = bare.Work();
        var exit = await other.AskAsync(ToRole("permissions"), Ct);
        Assert.Equal(RowState.NeedsYou, (await TheRow(other, exit)).State);   // no holder and no supervisor: the exit
    }

    [Fact]
    public async Task A_holder_of_answer_still_never_answers_a_question_about_work_its_own_session_made_while_root_does()
    {
        using var s = new Scratch();
        var work = s.Work();
        var maker = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
        await work.Access.SetAsync(new Rule("builder", Acts.Answer, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Owner, Ct);
        var id = await work.AskAsync(ToOwner() with { Makers = [maker.Id] }, work.Asker(), Ct);
        Assert.Equal("work.refused.own-work", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "mine", maker, Ct)));
        await work.AnswerAsync(id, Outcome.Pass, "root", work.Actors.Owner, Ct);
        Assert.Equal(Outcome.Pass, (await work.Answer(id)).Outcome);
    }

    [Fact]
    public async Task Only_the_actor_started_for_a_role_question_answers_it_and_never_a_family_of_its_asker_or_makers()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var asker = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
        var maker = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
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

        var unknown = await work.AskAsync(ToRole(asker: "builder-2") with { Makers = ["session-of-nobody"] }, Ct);   // a maker this home never minted cannot be checked
        await work.BindAsync(unknown);
        Assert.Equal("work.refused.own-work", await Refusal(() => work.AnswerAsync(unknown, Outcome.Pass, "x", work.Holder(), Ct)));
    }

    [Fact]
    public async Task A_check_is_never_answered_from_a_session_that_made_the_work_and_a_hand_over_or_a_helper_keeps_that_session()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var part = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder", Agent: "claude-code"));
        var handed = work.Actors.Mint(ActorKind.Agent, part, true, new ActorScope("builder", Agent: "codex-acp"));   // a hand-over keeps the session
        var helper = work.Actors.Mint(ActorKind.Agent, handed, true, new ActorScope("helper"));   // so does a helper a part starts
        var fresh = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("reader", Agent: "claude-code"));   // the same model in a session of its own
        var id = await work.AskAsync(ToRole() with { ActKind = "change.check", Makers = [part.Id, handed.Id] }, Ct);
        await work.BindHolderAsync(id, fresh.Id, work.Unanswered().Single().Holder!, Ct);

        foreach (var by in new[] { part, handed, helper })
            Assert.Equal("work.refused.own-work", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "mine", by, Ct)));
        await work.AnswerAsync(id, Outcome.Pass, "fine", fresh, Ct);
    }

    [Fact]
    public async Task A_questions_facts_and_the_bus_items_opened_for_it_carry_one_correlation_its_asked_facts_own()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine/ws"), Row("supervisor", "machine"));
        var work = s.Work();
        var id = await work.AskAsync(ToRole(), Ct);
        await work.FailedAsync(id, work.Unanswered().Single().Holder!, "the reader could not start", Ct);   // it stands vacant: no second request
        await work.AnswerAsync(id, Outcome.Pass, "sound", work.Actors.Owner, Ct);

        var thread = work.Bus.Journal().Where(p => p.Subject == id.Value).ToList();
        var asked = thread.Single(p => p.Kind == "question.asked@1");
        Assert.Equal(2, thread.Count(p => p.Kind == "request.opened@1"));   // the holder's, and its asker's: a failed holder opens no third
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

        Assert.True(await work.WithdrawAsync(id, work.Asker(), Ct));   // the asker needs it no more: a later candidate stands in its work's place

        Assert.Equal("work.refused.answered", await Refusal(() => work.AnswerAsync(id, Outcome.Pass, "late", work.Holder(), Ct)));
        Assert.Empty(work.Unanswered());
        Assert.NotNull(work.Bus.Request(request)!.End);
        Assert.Equal(Outcome.Refused, (await work.HeardAsync(id, Ct).WaitAsync(TimeSpan.FromSeconds(10))).Outcome);   // a wait on it ends
        Assert.Equal((RowState.Off, null), ((await TheRow(work, id)).State, (await TheRow(work, id)).WaitsOn));
        Assert.NotEqual(id, await work.AskAsync(ToRole(), Ct));
    }

    [Fact]
    public async Task Every_question_opens_a_review_request_its_reply_is_the_answer_a_restart_reads_again_with_no_receipt_and_a_withdrawal_ends_both_requests()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var answered = await Held(work, ToRole());
        var withdrawn = await Held(work, ToRole(what: "Is that one sound?") with { Subject = "run-2" });

        await work.AnswerAsync(answered, Outcome.Pass, "sound", work.Holder(), Ct, "stub-large");
        Assert.True(await work.WithdrawAsync(withdrawn, work.Asker(), Ct));
        Assert.False(await work.WithdrawAsync(answered, work.Asker(), Ct));   // an answered question is left as it is

        var second = s.Work();   // a restart: the answer is read from the request again
        var heard = await second.Answer(answered);
        Assert.Equal((Outcome.Pass, "sound", work.Holder().Id, "stub-large"), (heard.Outcome, heard.Words, heard.By, heard.Tier));
        Assert.Equal((Outcome.Refused, "withdrawn by its asker"), ((await second.Answer(withdrawn)).Outcome, (await second.Answer(withdrawn)).Words));   // a withdrawal is a refusal read the same way
        Assert.Equal((false, true), (second.QuestionOf(answered.Value)!.Taken, second.QuestionOf(withdrawn.Value)!.Taken));   // the answered one stays answered, the withdrawn one is withdrawn
        Assert.Equal(Outcome.Refused, second.Bus.Request(second.QuestionOf(withdrawn.Value)!.Request!)!.End!.Outcome);   // the holder's request ended with it
    }

    [Fact]
    public async Task A_review_request_another_caller_ends_is_only_the_wake_and_the_asker_hears_what_work_recorded()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var asked = await Held(work, ToRole());

        work.Bus.End(asked.Request, Outcome.Pass, "forged", work.Asker());   // not Work's answer: nothing was recorded

        var heard = await work.Answer(asked);
        Assert.Equal((Outcome.Refused, true), (heard.Outcome, work.QuestionOf(asked.Value)!.Taken));   // withdrawn, never a pass
    }

    [Fact]
    public async Task An_answer_to_a_question_whose_review_request_has_ended_is_refused_so_the_card_never_shows_yes_to_a_denied_asker()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        var asked = await Held(work, ToRole());

        work.Bus.End(asked.Request, Outcome.TimedOut, "no answer came by its deadline", work.Asker());   // the bus's end came before Work settled it

        Assert.Equal("work.refused.answered", await Refusal(() => work.AnswerAsync(asked, Outcome.Pass, "yes", work.Holder(), Ct)));
    }

    [Fact]
    public async Task Only_the_asking_session_withdraws_a_question_so_a_line_minted_again_after_a_restart_still_does()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var work = s.Work();
        Actor Mint(string line) => work.Actors.Mint(ActorKind.Job, null, false, new ActorScope("lines", line));
        var asked = await work.AskAsync(ToRole(), Mint("L1"), Ct);

        Assert.Equal("work.refused.not-asker", await Refusal(() => work.WithdrawAsync(asked, Mint("L2"), Ct)));   // another session's
        Assert.False(work.QuestionOf(asked.Value)!.Taken);
        Assert.True(await work.WithdrawAsync(asked, Mint("L1"), Ct));   // the same line's supervisor, minted again
    }

    [Fact]
    public async Task A_question_whose_asking_agent_died_with_the_host_is_withdrawn_at_the_next_start_so_no_card_is_left_for_nobody()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var first = s.Work();
        var asked = await first.AskAsync(ToRole(), first.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder")), Ct);   // asked as an agent: a builder's part

        var restarted = s.Work();   // the host was killed; its actors are ended as interrupted

        Assert.True(restarted.QuestionOf(asked.Value)!.Taken);
        Assert.Equal(Outcome.Refused, restarted.Bus.Request(asked.Request)!.End!.Outcome);
    }

    [Fact]
    public async Task A_question_past_its_deadline_reaches_its_waiting_asker_as_timed_out_by_its_requests_term()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var life = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var bus = work.Bus.RunAsync(life.Token);
        var id = await work.AskAsync(ToRole(), Ct);
        var waiting = work.HeardAsync(id, life.Token);

        clock.Now = Deadline.AddMinutes(1);

        var answered = await waiting.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal((id, Outcome.TimedOut, "deadline"), (answered.Id, answered.Outcome, answered.Reason));   // said by its reason, never as an answerer's words
        Assert.Equal("work", work.Actors.Get(answered.By)!.Role);   // the deadline's answer is Work's own, as the unit recorded it, not the bus's
        life.Cancel();
        await bus;
    }

    [Theory]
    [InlineData(24, 10)]         // the question's own deadline comes before its vacancy hours
    [InlineData(2, 24 * 60)]     // its vacancy hours come first, counted from when it became vacant
    public async Task A_vacant_role_reaches_the_final_exit_at_its_vacancy_hours_or_the_questions_own_deadline_whichever_comes_first_and_a_restart_keeps_the_count(int hours, int deadline)
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), $$"""{"vacancyHours":{{hours}},"roles":[]}""");
        var clock = new FakeClock();
        var work = s.Work(clock);
        var exit = TimeSpan.FromMinutes(Math.Min(hours * 60, deadline));

        var id = await work.AskAsync(ToRole() with { Deadline = clock.Now.AddMinutes(deadline) }, Ct);
        Assert.Empty((await TheRow(work, id)).Acts);
        clock.Now += exit - TimeSpan.FromMinutes(1);
        var restarted = s.Work(clock);
        Assert.Equal((RowState.NeedsYou, "work.waits.vacant"), ((await TheRow(restarted, id)).State, (await TheRow(restarted, id)).WaitsOn!.Words!.Key));   // vacant, after a restart too: shown as the owner's to mind, not yet theirs to answer
        using var life = new CancellationTokenSource(TimeSpan.FromSeconds(30)); var bus = hours * 60 < deadline ? restarted.Bus.RunAsync(life.Token) : Task.CompletedTask;   // where the vacancy comes first: the question's own deadline would answer it
        var watched = restarted.Rows.Single(r => r.Kind == "question").Watch(life.Token).GetAsyncEnumerator(life.Token);
        while (await watched.MoveNextAsync() && watched.Current is not Upserted { Row.Kind: "question" }) { }
        clock.Now += TimeSpan.FromMinutes(2);
        while (hours * 60 < deadline && await watched.MoveNextAsync() && watched.Current is not Upserted { Row.Detail.Words.Key: "work.exit.detail" }) { }   // the vacancy's timer tells the watcher
        life.Cancel(); await bus;
        foreach (var reader in new[] { work, s.Work(clock) })
        {
            var row = await TheRow(reader, id);
            Assert.Equal((RowState.NeedsYou, "work.exit.detail"), (row.State, row.Detail!.Words!.Key));
            Assert.Equal(["yes", "no"], row.Acts.Select(a => a.Verb));
        }
        var exited = (await TheRow(work, id)).Version;
        await work.AnswerAsync(id, Outcome.Pass, "fine", work.Actors.Owner, Ct);
        var answered = (await TheRow(work, id)).Version;
        Assert.True(exited < answered && answered == (await TheRow(work, id)).Version);   // an answered row stays as it is: no receipt follows it
    }

    [Fact]
    public async Task A_vacant_question_shows_whom_it_waits_for_until_when_and_a_supervisor_cast_or_a_vacancy_of_zero_moves_it_at_once()
    {
        using var s = new Scratch();
        void Cast(double hours, params string[] rows) => File.WriteAllText(Path.Combine(s.Path, "casting.json"), $$"""{"vacancyHours":{{hours}},"roles":[{{string.Join(",", rows)}}]}""");
        Cast(24, Row("reader", "machine/elsewhere"));
        var clock = new FakeClock();
        var work = s.Work(clock);
        Task<Asked> Vacant(string place) => work.AskAsync(ToRole(place: place) with { Deadline = clock.Now.AddDays(3) }, Ct);   // nobody holds the reader or supervises here: it waits vacant
        var (first, second) = (await Vacant("machine/ws/repo"), await Vacant("machine/other/repo"));
        async Task<Row> Card(QuestionId id)   // the card as the latest snapshot has it, among the other question's rows
        {
            using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await foreach (var change in work.Rows.Single(r => r.Kind == "question").Watch(bound.Token))
                if (change is Upserted u && u.Row.Id == $"question/{id.Value}") return u.Row;
            throw new TimeoutException();
        }

        var vacant = await Card(first);
        Assert.Equal((RowState.NeedsYou, "work.waits.vacant", "role.reader", clock.Now.AddHours(24), Shape.Card), (vacant.State, vacant.WaitsOn!.Words!.Key, vacant.WaitsOn.Words.Parts!["role"].Key, vacant.Deadline, vacant.Shape));   // on Home and in the strip
        Assert.Empty(vacant.Acts);   // not the owner's to answer before its exit

        clock.Now += TimeSpan.FromHours(1);
        Cast(24, Row("reader", "machine/elsewhere"), Row("supervisor", "machine/ws", "codex"));
        await work.RevisitAsync(Ct);
        Assert.Equal((RowState.Waiting, (Words?)null), ((await Card(first)).State, (await Card(first)).WaitsOn?.Words));   // to the supervisor cast since
        Assert.Equal(clock.Now.AddHours(23), (await Card(second)).Deadline);   // its count kept from when it became vacant

        Cast(0, Row("reader", "machine/elsewhere"), Row("supervisor", "machine/ws", "codex"));
        await work.RevisitAsync(Ct);
        var exit = await Card(second);
        Assert.Equal((RowState.NeedsYou, "work.exit.detail", "yes no"), (exit.State, exit.Detail!.Words!.Key, string.Join(' ', exit.Acts.Select(a => a.Verb))));   // a vacancy of none: the owner's now
    }

    [Fact]
    public void Casting_rows_written_at_a_repository_land_beside_the_rows_kept_and_answer_its_roles()
    {
        using var scratch = new Scratch();
        ISeats casts = new Seats(scratch.Work(), r => $"machine/{r.Value}");
        var repo = new RepoId("r");
        Assert.True(casts.Read() is { Fresh: true } fresh && fresh.Own("reader", "machine/r") is null && fresh.Wider("reader", "machine/r") is { Agent: "codex-acp" });   // a fresh home's default covers it
        Assert.Null(casts.Of("builder", repo));

        Assert.True(casts.Write(repo, [new Seat("builder", "machine/r", "claude-code", "acc-1"), new Seat("supervisor", "machine/r", "codex-acp", "any", "m")], []));

        Assert.Equal(new Seat("builder", "machine/r", "claude-code", "acc-1"), casts.Of("builder", repo));   // a row that names no mode runs the harness's own
        Assert.True(casts.Read().Own("supervisor", "machine/r") is { Account: "any", Model: "m" });
        Assert.True(casts.Read() is { Fresh: false } kept && kept.Own("reader", "machine/r") is null && kept.Wider("reader", "machine/r") is { Model: "gpt-6.2-sol" });   // the fresh rows were kept in the file
        Assert.True(casts.Write(repo, [], ["builder"]));
        Assert.Null(casts.Of("builder", repo));
        Assert.True(casts.Write(repo, [new Seat("panel", "machine/r", "claude-code", "any")], []) && casts.Write(repo, [new Seat("panel", "machine/r", "codex-acp", "any")], []));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(File.ReadAllText(Path.Combine(scratch.Path, "casting.json")), "\"panel\""));   // a panel is a row an agent: casting one keeps the other
        File.WriteAllText(Path.Combine(scratch.Path, "casting.json"), "{ not json");
        Assert.False(casts.Write(repo, [new Seat("builder", "machine/r", "claude-code", "any")], []));   // a cast that cannot be read is left for its owner to mend
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(scratch.Path, "casting.json")));
    }

    [Fact]
    public async Task A_question_whose_holder_failed_is_the_owners_at_once_and_its_card_offers_its_answers()
    {
        using var s = new Scratch();
        Cast(s, Row("reader", "machine"));   // a vacancy of a day: the exit is not waited for
        var work = s.Work();
        var id = await work.AskAsync(ToRole() with { ActKind = Daoris.Access.Call.Run, Evidence = "npm test" }, Ct);   // a grant ruled `ask(role)`
        await work.FailedAsync(id, work.Unanswered().Single().Holder!, "the reader could not start", Ct);

        var row = await TheRow(work, id);
        Assert.Equal(RowState.NeedsYou, row.State);
        Assert.Equal(["yes", "no"], row.Acts.Select(a => a.Verb));
    }

    [Fact]
    public async Task A_says_deadline_lies_a_day_past_its_vacancy_even_at_the_longest_vacancy()
    {
        using var s = new Scratch();
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), """{"roles":[],"vacancyHours":720}""");
        var work = s.Work();
        var id = await work.AskAsync(ToRole("supervisor", "machine") with { ActKind = Question.Say, Evidence = "stuck" }, Ct);

        var say = work.QuestionOf(id.Value)!;
        Assert.True(say.Asked.Deadline > say.VacantUntil);   // its exit comes first, with time left to answer it
    }
}
