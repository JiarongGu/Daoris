using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What a role cast outside any session does through the same decisions as every role: asks a repository for a part by the one open path, and changes configuration only where the
/// gate allows it, the owner's card the first time (D401).</summary>
public class ActTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static Actor Assistant(Work work) => work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));

    static ActAsk Configure(string repo) => new(Acts.Configure, new RepoId(repo), "The Daoris assistant asks to change configuration", "stub", TimeSpan.FromMinutes(5), "set_setting line main");

    static async Task<Row> Card(Work work)
    {
        using var cts = new CancellationTokenSource(Guard);
        await foreach (var change in work.Rows.Single(r => r.Kind == "question").Watch(cts.Token))
            if (change is Upserted { Row: { Shape: Shape.Card, State: RowState.NeedsYou } row }) return row;
        throw new InvalidOperationException("no card was put");
    }

    static async Task Press(Work work, Row card, string verb) =>
        Assert.Null((await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(card.Id, verb, null, card.Version, work.Actors.Owner), Ct)).Refusal);

    [Fact]
    public async Task A_role_with_no_session_row_asks_parts_by_the_one_path_of_the_owners_said_and_under_the_starting_rules_each_opens_at_once_from_its_own_session()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        var said = await work.SayAsync("Do two things", work.Actors.Owner, Ct);
        var from = new SessionId(by.Session);   // an id with no row of its own in the ledger

        var first = (await work.PartAsync(new PartAsk(new RepoId("alpha"), "the api", "add it") { Said = said, From = from }, by, Ct)).Session!;
        var second = (await work.PartAsync(new PartAsk(new RepoId("beta"), "the docs", "write them") { Said = said, From = from }, by, Ct)).Session!;

        Assert.Equal([first, second], work.PartsOf(from).Select(p => p.Part));
        Assert.Equal(["Do two things", "Do two things"], [work.WordsOfSessions()[first.Value].Said, work.WordsOfSessions()[second.Value].Said]);   // one said for both
    }

    [Fact]
    public async Task A_configuring_act_with_no_rule_is_the_owners_card_once_does_it_and_asks_again_next_time_and_no_leaves_it_undone()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);

        var once = work.ActAsync(Configure("r"), by, Ct);
        await Press(work, await Card(work), "yes");
        Assert.Equal(Outcome.Pass, (await once.WaitAsync(Guard)).Outcome);

        var again = work.ActAsync(Configure("r"), by, Ct);   // asked again: nothing was remembered
        await Press(work, await Card(work), "no");
        var refused = await again.WaitAsync(Guard);
        Assert.Equal((Outcome.Refused, true), (refused.Outcome, refused.Answered is not null));
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Act == Acts.Configure);
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Configure("r"), work.Actors.Owner, Ct)).Outcome);   // root's own presses never ask
    }

    [Fact]
    public async Task An_always_writes_the_rule_for_its_place_alone_so_the_next_act_there_is_not_asked_another_repository_is_and_a_deny_refuses_with_no_card()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);

        var always = work.ActAsync(Configure("r"), by, Ct);
        await Press(work, await Card(work), "always-repository");
        Assert.Equal(Outcome.Pass, (await always.WaitAsync(Guard)).Outcome);
        Assert.Contains(work.Access.Standing().Rules, r => (r.Role, r.Act, r.Place, r.Effect) == ("assistant", Acts.Configure, "machine/r", Effect.Allow));
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Configure("r"), by, Ct).WaitAsync(Guard)).Outcome);   // no card: it came back

        var other = work.ActAsync(Configure("other"), by, Ct);   // a rule at one repository covers no other
        await Press(work, await Card(work), "no");
        Assert.Equal(Outcome.Refused, (await other.WaitAsync(Guard)).Outcome);

        await work.Access.SetAsync(new Rule("assistant", Acts.Configure, null, "machine/z", null, Effect.Deny, null, default, ""), work.Actors.Owner, Ct);
        var denied = await work.ActAsync(Configure("z"), by, Ct).WaitAsync(Guard);
        Assert.Equal(Outcome.Refused, denied.Outcome);
        Assert.Null(denied.Answered);   // nobody was asked
    }

    [Fact]
    public async Task A_part_is_found_again_only_under_the_said_it_was_asked_in_so_a_later_turn_opens_anew_and_a_builders_reask_after_its_exit_finds_its_part()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        var (first, later) = (await work.SayAsync("one", work.Actors.Owner, Ct), await work.SayAsync("two", work.Actors.Owner, Ct));
        var from = new SessionId(by.Session);
        Task<Parted> Ask(SaidId said) => work.PartAsync(new PartAsk(new RepoId("alpha"), "the api", "add it") { Said = said, From = from }, by, Ct);

        var part = (await Ask(first)).Session!;
        Assert.Equal(part, (await Ask(first)).Session);   // the same turn's re-ask is the one part
        await work.ExitAsync(part, "main@abc123", null, work.Actors.Owner, Ct);
        Assert.NotEqual(part, (await Ask(later)).Session);   // a later turn asking the same title opens anew, never reuses the exited part

        var said = await work.SayAsync("build", work.Actors.Owner, Ct);
        var asker = await work.Opened(said, new RepoId("alpha"), "the thing", "build it");
        var made = await work.Part(asker, new RepoId("beta"), "the docs", "write them");
        await work.ExitAsync(made, null, "done elsewhere", work.Actors.Owner, Ct);
        Assert.Equal(made, await work.Part(asker, new RepoId("beta"), "the docs", "again"));   // a builder's said is its chain's: its re-ask after a kill finds its part
    }

    [Fact]
    public async Task A_said_is_written_at_the_first_open_that_passes_and_never_for_a_part_a_rule_denies()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        var from = new SessionId(by.Session);
        var written = 0;
        Task<SaidId> Saying() { written++; return work.SayAsync("words", work.Actors.Owner, Ct); }
        await work.Access.SetAsync(new Rule("assistant", Call.Part, null, "machine/denied", null, Effect.Deny, null, default, ""), work.Actors.Owner, Ct);

        var refused = await work.PartAsync(new PartAsk(new RepoId("denied"), "x", "y") { Saying = Saying, From = from }, by, Ct);
        Assert.Equal((Outcome.Refused, 0, false), (refused.Outcome, written, work.Asked));
        var opened = await work.PartAsync(new PartAsk(new RepoId("alpha"), "x", "y") { Saying = Saying, From = from }, by, Ct);
        Assert.Equal((Outcome.Pass, 1, true), (opened.Outcome, written, work.Asked));
    }

    [Fact]
    public async Task A_question_her_earlier_actor_asked_is_not_answered_from_her_session_after_a_restart_mints_another_actor_in_it()
    {
        using var s = new Scratch();
        var work = s.Work();
        var (before, after) = (Assistant(work), Assistant(work));   // the same session, two actors
        await work.Access.SetAsync(new Rule("assistant", Acts.Answer, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Owner, Ct);

        var asking = work.ActAsync(Configure("r"), before, Ct);
        var card = await Card(work);
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.AnswerAsync(new QuestionId(card.Id["question/".Length..]), Outcome.Pass, "yes", after, Ct));
        Assert.Equal(WorkWords.RefusedOwnWork, refused.Reason.Key);
        await Press(work, card, "no");
        Assert.Equal(Outcome.Refused, (await asking.WaitAsync(Guard)).Outcome);
    }

    [Fact]
    public async Task What_she_asked_is_listed_after_a_restart_with_how_it_ended_and_the_reply_of_its_request()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        var said = await work.SayAsync("words", work.Actors.Owner, Ct);
        var from = new SessionId(by.Session);
        var part = (await work.PartAsync(new PartAsk(new RepoId("alpha"), "the api", "add it") { Said = said, From = from }, by, Ct)).Session!;
        await work.ExitAsync(part, "main@abc123", null, work.Actors.Owner, Ct);

        var restarted = s.Work();
        Assert.Equal([part], restarted.PartsOf(from).Select(p => p.Part));
        Assert.Equal((true, "main@abc123"), (restarted.ExitOf(part).Exited, restarted.ExitOf(part).Landed));
        Assert.Equal("main@abc123", (await restarted.ReplyAsync(part, Ct)).Evidence);
    }
}
