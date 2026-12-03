using Daoris.Access;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class PortTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static void Cast(Scratch s, string role, string place) =>
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), $$"""{"roles":[{"role":"{{role}}","place":"{{place}}","agent":"claude","account":"any"}]}""");

    /// <summary>The port over a home, handing every question the makers a run has (the asker, unless it is told otherwise), as Delivery does.</summary>
    sealed class Reviewing(Reviews inner, Func<SessionId, IReadOnlyList<string>> makers) : IReviews
    {
        public Task<string> AskAsync(SessionId run, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null, IReadOnlyList<string>? given = null, string? requirement = null) =>
            inner.AskAsync(run, repo, commit, role, why, ct, ifYes, ifNo, kind, paths, given ?? makers(run), requirement);
        public string? Resolver(RepoId repo, string line, IReadOnlyList<string> paths, string? once = null) => inner.Resolver(repo, line, paths, once);
    }

    static Reviewing Made(Work work, Func<RepoId, string>? of = null, IClock? clock = null, Func<SessionId, IReadOnlyList<string>>? makers = null) => new(new Reviews(work, new Seats(work, of), clock), makers ?? (_ => [work.Asker().Id]));

    /// <summary>The question a request Work opened stands for: its subject.</summary>
    static QuestionState Asked(Work work, string request) => work.QuestionOf(work.Bus.Request(request)!.Asked.Subject)!;

    static string Id(Daoris.Kernel.Rows.Row row) => row.Id["question/".Length..];

    [Fact]
    public async Task Deliverys_requirement_reaches_the_holder_of_its_role_and_one_nobody_holds_waits_vacant_for_its_exit()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = Made(work, null, new FakeClock());
        Cast(s, "permissions", "machine");   // a casting that names no reader (a fresh home casts one)
        var vacant = await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c0", "reader", "no answerer is ready", Ct);   // asked all the same: the vacancy carries it
        Assert.Equal("work.waits.vacant", (await Rows.Of(work, "question", 1))[$"question/{Asked(work, vacant).Id}"].WaitsOn!.Words!.Key);
        Assert.True(Asked(work, vacant) is { } q && q.Asked.Deadline > q.VacantUntil);   // its exit reaches the owner before its deadline

        Cast(s, "reader", "machine");
        var request = await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct);
        var id = new QuestionId(Asked(work, request).Id);
        Assert.Equal(("review", "reader"), (work.Bus.Request(request)!.Asked.Kind, work.Bus.Request(request)!.Asked.Answerer));   // one bus request stands for the question
        await work.BindAsync(id);
        await work.AnswerAsync(id, Outcome.Red, "a gap in the tests", work.Holder(), Ct, "stub-large");

        var end = work.Bus.Request(request)!.End!;   // the answer ends it, with who answered and the tier that ran
        Assert.Equal((Outcome.Red, "a gap in the tests", work.Holder().Id, "stub-large"), (end.Outcome, end.Words, end.By, end.Tier));
    }

    [Fact]
    public async Task Each_requirement_and_the_landing_decision_on_one_candidate_is_its_own_question_so_one_answer_never_passes_another_and_roots_card_is_the_owners_at_once()
    {
        using var s = new Scratch();
        Cast(s, "supervisor", "machine");
        var work = s.Work();
        var answerers = Made(work, null, new FakeClock());
        var run = new SessionId("r1");
        var checks = await answerers.AskAsync(run, new RepoId("r"), "c1", IReviews.Root, "checks could not be given", Ct, requirement: "checks");
        var reader = await answerers.AskAsync(run, new RepoId("r"), "c1", IReviews.Root, "reader could not be given", Ct, requirement: "reader");
        Assert.NotEqual(checks, reader);
        var root = Asked(work, reader);
        Assert.Equal(("exit", "change.check", false), (root.Held, root.Asked.ActKind, root.Asked.ToOwner));   // the owner's card at once, no holder walked to
        await work.AnswerAsync(new QuestionId(Asked(work, checks).Id), Outcome.Pass, "yes", work.Actors.Owner, Ct);
        Assert.Null(work.Bus.Request(reader)!.End);   // root's yes to one check is not its yes to the other

        var review = await answerers.AskAsync(run, new RepoId("r"), "c1", "supervisor", "no answerer is ready", Ct);
        await work.BindAsync(new QuestionId(Asked(work, review).Id), "supervisor");
        await work.AnswerAsync(new QuestionId(Asked(work, review).Id), Outcome.Pass, "fine", work.Holder(), Ct);
        var decision = await answerers.AskAsync(run, new RepoId("r"), "c1", "supervisor", "it still conflicts", Ct, "sent back", "stops", IReviews.Land);
        Assert.NotEqual(review, decision);
        Assert.Null(work.Bus.Request(decision)!.End);   // the decision is put to its answerer, not read from the review that passed
    }

    [Fact]
    public async Task An_answer_written_before_a_kill_ended_its_request_is_ended_with_the_recorded_answer_at_the_next_start()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var first = s.Work();
        var request = await Made(first, null, new FakeClock()).AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "why", Ct);
        var id = Asked(first, request).Id;
        var holder = first.Holder();
        first.Dispose();
        new FactLog<QuestionFact>(s.Path, "questions", new FakeClock()).Append(new QuestionFact("answered", id, Outcome: Outcome.Pass, Words: "fine", By: holder.Id));   // the answer was written, the kill came before the request's end

        var second = s.Work();

        var end = second.Bus.Request(request)!.End!;
        Assert.Equal((Outcome.Pass, "fine", holder.Id), (end.Outcome, end.Words, end.By));
    }

    [Fact]
    public async Task A_review_request_that_ends_before_its_question_is_answered_withdraws_the_question_and_one_answered_is_left_as_it_stands()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        var answerers = Made(work, null, new FakeClock());
        var withdrawn = await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct);
        var answered = await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c2", "reader", "no answerer is ready", Ct);
        await work.BindAsync(new QuestionId(Asked(work, answered).Id));
        await work.AnswerAsync(new QuestionId(Asked(work, answered).Id), Outcome.Pass, "fine", work.Holder(), Ct);

        work.Bus.End(withdrawn, Outcome.Refused, "withdrawn", work.Asker(), evidence: "withdrawn");   // its asker no longer wants it

        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await work.Bus.WaitAsync(new Wait(Request: Asked(work, withdrawn).Request), bound.Token);   // the unit hears the end: it withdraws the question and ends the holder's request
        Assert.True(Asked(work, withdrawn).Taken);
        Assert.Equal(Outcome.Refused, (await work.HeardAsync(new Asked(Asked(work, withdrawn).Id, withdrawn), Ct)).Outcome);   // a withdrawn question reads as refused
        Assert.Equal(Outcome.Pass, Asked(work, answered).Answer!.Outcome);
    }

    [Fact]
    public async Task A_question_asked_again_while_it_waits_is_the_same_request_and_once_answered_a_new_one_its_reply_standing_in_the_bus_log_with_no_receipt()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        var answerers = Made(work, null, new FakeClock());
        var first = await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct);
        await work.BindAsync(new QuestionId(Asked(work, first).Id));
        Assert.Equal(first, await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct));   // it waits: the same request
        await work.AnswerAsync(new QuestionId(Asked(work, first).Id), Outcome.Red, "a gap in the tests", work.Holder(), Ct);   // nobody awaits it

        Assert.NotEqual(first, await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct));   // answered: asked again is a new question
        Assert.NotEqual(first, await answerers.AskAsync(new SessionId("r1"), new RepoId("r"), "c2", "reader", "no answerer is ready", Ct));   // the next candidate's is its own
        Assert.Equal(Outcome.Red, work.Bus.Request(first)!.End!.Outcome);   // its reply stands in the bus's log: no receipt is written or needed
        Assert.Equal("a gap in the tests", work.Bus.Request(first)!.End!.Words);
    }

    [Fact]
    public async Task Deliverys_question_is_asked_as_the_runs_own_actor_never_as_works_and_an_actor_this_home_never_minted_asks_nothing()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        await Made(work, null, new FakeClock()).AskAsync(new SessionId("r1"), new RepoId("r"), "c1", "reader", "no answerer is ready", Ct);

        var asker = work.Actors.Get(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Actor)!;
        Assert.Equal((ActorKind.Job, "delivery", "r1"), (asker.Kind, asker.Role, asker.Session));
        var question = new Question("delivery:r2", "none", "reader", false, "Sound?", "", "", "", "", DateTimeOffset.UtcNow.AddHours(1), "r2");
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AskAsync(question, asker with { Id = "actor-forged" }, Ct));
        Assert.Equal("work.refused.actor", refused.Reason.Key);
    }

    [Fact]
    public async Task A_landing_a_rule_of_the_builder_role_makes_the_owners_is_asked_of_the_owner_the_question_carrying_the_role_so_its_recheck_reads_the_same_call_and_a_recheck_is_one_decided_fact()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = Made(work, r => $"machine/ws/{r.Value}");
        await work.Access.SetAsync(new Rule("builder", "land", null, "machine/ws/gamma", null, Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);
        Assert.Equal("owner", answerers.Resolver(new RepoId("gamma"), "main", ["a.cs"], once: "r9/c9"));
        Assert.Equal("owner", answerers.Resolver(new RepoId("gamma"), "main", ["a.cs"], once: "r9/c9"));   // a recheck, a retry
        Assert.Equal(1, Directory.GetFiles(s.Path, "decided.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Count(l => l.Contains("\"type\":\"decided\"")));
        var asked = Asked(work, await answerers.AskAsync(new SessionId("r9"), new RepoId("gamma"), "c9c9c9c", "owner", "no answerer is ready", Ct));   // the re-check at the question: not refused as no owner's
        Assert.Equal(("builder", true), (asked.Asked.Principal, asked.Asked.ToOwner));
    }

    [Fact]
    public async Task A_landing_is_the_owners_where_the_policy_says_so_and_only_there_and_their_requirement_is_put_to_them_at_once()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = Made(work, r => $"machine/ws/{r.Value}");
        Assert.Null(answerers.Resolver(new RepoId("alpha"), "main", ["a.cs"]));

        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/alpha", null, Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);

        Assert.Equal(("owner", null), (answerers.Resolver(new RepoId("alpha"), "main", ["a.cs"]), answerers.Resolver(new RepoId("beta"), "main", ["a.cs"])));
        await work.Access.SetAsync(new Rule("builder", "land", null, "machine/ws/beta", null, Effect.Deny, null, default, ""), work.Actors.Owner, Ct);   // a rule of a role for a landing, and a deny
        Assert.Equal(IReviews.Denied, answerers.Resolver(new RepoId("beta"), "main", ["a.cs"], once: "r1/c1"));
        Assert.Equal(IReviews.Denied, answerers.Resolver(new RepoId("beta"), "main", ["a.cs"], once: "r1/c1"));   // acted on again: the same decision
        Assert.Equal(1, Directory.GetFiles(s.Path, "decided.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Count(l => l.Contains("\"type\":\"decided\"")));
        await work.Access.RemoveAsync("builder", "land", null, "machine/ws/beta", null, work.Actors.Owner, Ct);
        var asked = Asked(work, await answerers.AskAsync(new SessionId("r1"), new RepoId("alpha"), "c0ffee1", "owner", "no answerer is ready", Ct));
        Assert.Equal(("owner", true, "land", "machine/ws/alpha"), (asked.Held, asked.Asked.ToOwner, asked.Asked.ActKind, asked.Asked.Place));   // never vacant for a day first
        Assert.Equal((false, true, "alpha c0ffee1"), (asked.Asked.What.Contains("no answerer"), asked.Asked.WhereToLook.Contains("line's session"), asked.Asked.Evidence));   // Delivery's own state is no words of the holder's; the owner decides on the candidate
        var card = (await Rows.Of(work, "question", 1)).Values.Single();
        Assert.Equal(("work.kind.land", "work.land.detail", false), (card.Title.Words!.Key, card.Detail!.Words!.Key, System.Text.Json.JsonSerializer.Serialize(card).Contains("lands on the line")));   // the card in the catalogue's words
        var (decided, reviewed) = (Asked(work, await answerers.AskAsync(new SessionId("r2"), new RepoId("alpha"), "c0ffee2", "supervisor", "it still conflicts", Ct, "sent back", "stops", IReviews.Land)), Asked(work, await answerers.AskAsync(new SessionId("r3"), new RepoId("alpha"), "c0ffee3", "reader", "no answerer is ready", Ct)));
        Assert.Equal(("land", "alpha c0ffee2", "change.check"), (decided.Asked.ActKind, decided.Asked.Evidence, reviewed.Asked.ActKind));   // only the landing decision Delivery puts to a role is a landing's; a requirement passed up is a check
    }

    [Fact]
    public async Task A_review_statement_on_a_landing_names_its_role_and_a_check_of_a_run_whose_makers_are_unknown_is_the_owners_never_a_holders()
    {
        using var s = new Scratch();
        Cast(s, "reader", "machine");
        var work = s.Work();
        var maker = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder", Agent: "claude-code"));
        var answerers = Made(work, r => $"machine/ws/{r.Value}", null, run => run.Value == "r1" ? [maker.Id] : run.Value == "r2" ? [maker.Id, "actor-forgotten"] : []);
        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/alpha", null, Effect.Ask, "supervisor", default, ""), work.Actors.Owner, Ct);
        Assert.Equal(("supervisor", null), (answerers.Resolver(new RepoId("alpha"), "main", ["a.cs"]), answerers.Resolver(new RepoId("beta"), "main", ["a.cs"])));

        var held = Asked(work, await answerers.AskAsync(new SessionId("r1"), new RepoId("alpha"), "c1", "reader", "why", Ct));
        var gone = Asked(work, await answerers.AskAsync(new SessionId("r2"), new RepoId("alpha"), "c1", "reader", "why", Ct));   // one of its makers cannot be read: no waiting a turn per holder
        var none = Asked(work, await answerers.AskAsync(new SessionId("r3"), new RepoId("alpha"), "c1", "reader", "why", Ct));   // its line is gone
        Assert.Equal(("role", "vacant", "vacant", "change.check", "separation"), (held.Held, gone.Held, none.Held, none.Asked.ActKind, Assert.Single(none.Tried).Reason));   // vacant, and the owner's at its exit, never a holder's
    }

    [Fact]
    public async Task A_landing_card_says_it_names_files_only_where_the_deciding_row_has_paths()
    {
        using var s = new Scratch();
        var work = s.Work();
        var answerers = Made(work, r => $"machine/ws/{r.Value}");
        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/alpha", ["a.cs"], Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);
        await work.Access.SetAsync(new Rule("*", "land", null, "machine/ws/beta", null, Effect.Ask, Gate.Owner, default, ""), work.Actors.Owner, Ct);
        await answerers.AskAsync(new SessionId("r1"), new RepoId("alpha"), "c0ffee1", "owner", "", Ct, paths: ["a.cs"]);
        await answerers.AskAsync(new SessionId("r2"), new RepoId("beta"), "c0ffee2", "owner", "", Ct, paths: ["a.cs"]);
        var cards = await Rows.Of(work, "question", 4);
        Assert.Equal(["work.land.detail", "work.land.detail.paths"], cards.Values.Where(c => c.Kind == "question").Select(c => c.Detail!.Words!.Key).Order());
    }

    [Fact]
    public async Task A_say_nobody_holds_waits_vacant_and_its_exit_is_the_owners_card_and_while_a_supervisor_holds_it_it_is_agents_talk_that_a_maker_never_answers()
    {
        using var s = new Scratch();
        var work = s.Work();
        var builder = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder"));
        var line = work.Actors.Mint(ActorKind.Job, null, new ActorScope("lines", "l1"));
        Question Say(string words) => new("line:l1", "none", "supervisor", false, $"builder: {words}", "the builder is told you agree and goes on", "the builder is told you do not, and waits for your word in its line",
            "line/l1", "", new FakeClock().Now.AddDays(30), $"l1/say-{Guid.NewGuid():N}") { Place = "machine", Makers = [builder.Id], ActKind = Question.Say, Evidence = words };
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), """{"roles":[],"vacancyHours":0}""");   // a vacancy whose exit comes at once
        var told = (await work.AskAsync(Say("the gate names a file this change removes"), line, Ct)).Value;   // a builder's say waits on no holder: its exit is the owner's card
        var (said, card) = (await Rows.Of(work, "question", 3), $"question/{told}");   // the card, who was tried, and the words; the exit's lead, then what was tried
        Assert.Equal((Daoris.Kernel.Rows.RowState.NeedsYou, "work.kind.line.say", "work.say.exit", true, Daoris.Kernel.Rows.Shape.Card, 2, "the gate names a file this change removes"),
            (said[card].State, said[card].Title.Words!.Key, said[card].Detail!.Words!.Key, said[card].Detail!.Words!.Times!.ContainsKey("since"), said[card].Shape, said[card].Acts.Count, said[$"evidence/{told}"].Title.Authored));
        Cast(s, "supervisor", "machine");
        await work.AskAsync(Say("two turns, no commit") with { ActKind = null, Evidence = null, Subject = "l1/stall-0" }, line, Ct);   // a stall, asked beside it
        var id = await work.AskAsync(Say("and another thing"), line, Ct);
        var talk = (await Rows.Of(work, "question", 6))[$"question/{id.Value}"];   // while a supervisor holds it, it is agents' talk
        Assert.Equal((Daoris.Kernel.Rows.Shape.Fold, null, "work.kind.line.say"), (talk.Shape, talk.Detail, talk.Title.Words!.Key));
        await work.BindHolderAsync(id, builder.Id, work.Unanswered().Single(q => q.Id == id.Value).Holder!, Ct);   // even a maker bound as the holder
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AnswerAsync(id, Outcome.Pass, "fine", builder, Ct));
        Assert.Equal("work.refused.own-work", refused.Reason.Key);
    }
}
