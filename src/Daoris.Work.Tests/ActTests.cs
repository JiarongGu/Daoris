using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What a role cast outside any session does through the same decisions as every role: asks a repository for a part by the one open path, and changes configuration only where the
/// gate allows it, root's card the first time (D401).</summary>
public class ActTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static Actor Assistant(Work work) => work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));

    static ActAsk Configure(string repo) => new(Acts.Configure, new RepoId(repo), "The Daoris assistant asks to change configuration", "stub", TimeSpan.FromMinutes(5), "set_setting line main");

    /// <summary>A held act a rule may name (closing a session): unlike a configuration or a grant, a card for it offers the answers that write a rule.</summary>
    static ActAsk Closing(string repo) => new(Acts.Close, new RepoId(repo), "The Daoris assistant asks to close a session", "stub", TimeSpan.FromMinutes(5), "close line main");

    static async Task<Row> Card(Work work)
    {
        using var cts = new CancellationTokenSource(Guard);
        await foreach (var change in work.Rows.Single(r => r.Kind == "question").Watch(cts.Token))
            if (change is Upserted { Row: { Shape: Shape.Card, State: RowState.NeedsYou } row }) return row;
        throw new InvalidOperationException("no card was put");
    }

    static async Task Press(Work work, Row card, string verb) =>
        Assert.Null((await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(card.Id, verb, null, card.Version, work.Actors.Root), Ct)).Refusal);

    [Fact]
    public async Task A_role_with_no_session_row_asks_parts_by_the_one_path_of_roots_said_and_under_the_starting_rules_each_opens_at_once_from_its_own_session()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        var said = await work.SayAsync("Do two things", work.Actors.Root, Ct);
        var from = new SessionId(by.Session);   // an id with no row of its own in the ledger

        var first = (await work.PartAsync(new PartAsk(new RepoId("alpha"), "the api", "add it") { Said = said, From = from }, by, Ct)).Session!;
        var second = (await work.PartAsync(new PartAsk(new RepoId("beta"), "the docs", "write them") { Said = said, From = from }, by, Ct)).Session!;

        Assert.Equal([first, second], work.PartsOf(from).Select(p => p.Part));
        Assert.Equal(["Do two things", "Do two things"], [work.WordsOfSessions()[first.Value].Said, work.WordsOfSessions()[second.Value].Said]);   // one said for both
    }

    [Fact]
    public async Task A_configuring_act_with_no_rule_is_roots_card_once_does_it_and_asks_again_next_time_and_no_leaves_it_undone()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);

        var once = work.ActAsync(Configure("r"), by, Ct);
        var configure = await Card(work);
        Assert.Equal(["yes", "no"], configure.Acts.Select(x => x.Verb));   // a card that changes configuration offers Once and No alone: a standing power is given in Settings
        Assert.Equal("work.act.once", configure.Acts[0].Label.Key);
        await Press(work, configure, "yes");
        Assert.Equal(Outcome.Pass, (await once.WaitAsync(Guard)).Outcome);

        var again = work.ActAsync(Configure("r"), by, Ct);   // asked again: nothing was remembered
        await Press(work, await Card(work), "no");
        var refused = await again.WaitAsync(Guard);
        Assert.Equal((Outcome.Refused, true), (refused.Outcome, refused.Answered is not null));
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Act == Acts.Configure);
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Configure("r"), work.Actors.Root, Ct)).Outcome);   // root's own presses never ask
    }

    [Fact]
    public async Task An_always_writes_the_rule_for_its_place_alone_so_the_next_act_there_is_not_asked_another_repository_is_and_a_deny_refuses_with_no_card()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);

        var always = work.ActAsync(Closing("r"), by, Ct);
        await Press(work, await Card(work), "always-repository");
        Assert.Equal(Outcome.Pass, (await always.WaitAsync(Guard)).Outcome);
        Assert.Contains(work.Access.Standing().Rules, r => (r.Role, r.Act, r.Place, r.Effect) == ("assistant", Acts.Close, "machine/r", Effect.Allow));
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Closing("r"), by, Ct).WaitAsync(Guard)).Outcome);   // no card: it came back

        var other = work.ActAsync(Closing("other"), by, Ct);   // a rule at one repository covers no other
        await Press(work, await Card(work), "no");
        Assert.Equal(Outcome.Refused, (await other.WaitAsync(Guard)).Outcome);

        await work.Access.SetAsync(new Rule("assistant", Acts.Close, null, "machine/z", null, Effect.Deny, null, default, ""), work.Actors.Root, Ct);
        var denied = await work.ActAsync(Closing("z"), by, Ct).WaitAsync(Guard);
        Assert.Equal(Outcome.Refused, denied.Outcome);
        Assert.Null(denied.Answered);   // nobody was asked
    }

    [Fact]
    public async Task A_session_grant_allows_within_the_askers_session_only_is_offered_only_where_the_ledger_holds_that_session_open_and_ends_with_the_sessions_exit()
    {
        using var s = new Scratch();
        var work = s.Work();
        var said = await work.SayAsync("Do two things", work.Actors.Root, Ct);
        var (one, two) = (await work.Opened(said, new RepoId("alpha"), "first", "b"), await work.Opened(said, new RepoId("alpha"), "second", "b"));
        Actor Builder(SessionId id) => work.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder", Session: id.Value));
        var (a, b) = (Builder(one), Builder(two));

        var first = work.ActAsync(Closing("r"), a, Ct);
        var card = await Card(work);
        Assert.Equal(["yes", "session", "for-60", "for-1440", "always-repository", "always-machine", "no", "never-repository", "never-machine"], card.Acts.Select(x => x.Verb));
        await Press(work, card, "session");
        Assert.Equal(Outcome.Pass, (await first.WaitAsync(Guard)).Outcome);
        Assert.Contains(work.Access.Standing().Rules, r => (r.Role, r.Act, r.Place, r.Session) == ("builder", Acts.Close, "machine/r", one.Value));
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Closing("r"), a, Ct).WaitAsync(Guard)).Outcome);   // no card: the same session

        var other = work.ActAsync(Closing("r"), b, Ct);   // another session of the same role is asked
        await Press(work, await Card(work), "no");
        Assert.Equal(Outcome.Refused, (await other.WaitAsync(Guard)).Outcome);

        await work.ExitAsync(one, null, null, work.Actors.Root, Ct);
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Session is not null);
    }

    [Fact]
    public async Task A_session_rule_whose_session_is_not_open_in_the_ledger_matches_nothing_and_is_not_in_the_settings_with_no_sweep_and_no_restart()
    {
        using var s = new Scratch();
        using var work = s.Work();
        await work.Access.SetAsync(new Rule("assistant", Acts.Configure, null, "machine/r", null, Effect.Allow, null, default, "", Session: "s-desk0001"), work.Actors.Root, Ct);   // its session never opened here
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Session is not null);
        Assert.Equal(Effect.Ask, work.Access.Decide(Call.Of(Acts.Configure, "machine/r", "a", "assistant", session: "s-desk0001")).Effect);
    }

    [Fact]
    public async Task A_command_is_decided_and_put_by_the_same_act_as_any_allowed_or_denied_with_no_card_else_root_is_asked_and_only_what_changes_the_decision_is_offered()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        ActAsk Run(string command) => new(Call.Run, null, $"asks to run {command}", "stub", TimeSpan.FromMinutes(5), command) { Parts = [p => p == command], Patterns = [command] };
        Task Rule(string pattern, Effect effect, string? resolver = null) => work.Access.SetAsync(new Rule("assistant", Call.Run, pattern, "machine", null, effect, resolver, default, ""), work.Actors.Root, Ct);

        await Rule("ls", Effect.Allow);
        await Rule("rm *", Effect.Deny);
        Assert.Equal((Outcome.Pass, false), await Acted(work.ActAsync(Run("ls"), by, Ct)));   // allowed: no card
        Assert.Equal((Outcome.Refused, false), await Acted(work.ActAsync(Run("rm *"), by, Ct)));   // denied: no card

        var unruled = work.ActAsync(Run("make docs"), by, Ct);   // no rule: root, and every answer would change the decision
        var card = await Card(work);
        Assert.Equal(["yes", "for-60", "for-1440", "always-machine", "no", "never-machine"], card.Acts.Select(x => x.Verb).Where(v => !v.Contains(':')));   // not the reviews of each role cast
        await Press(work, card, "no");
        Assert.Equal(Outcome.Refused, (await unruled.WaitAsync(Guard)).Outcome);

        await Rule("make docs", Effect.Ask, "root");   // an ask of root stands at the machine: only the always that replaces it changes anything
        var asked = work.ActAsync(Run("make docs"), by, Ct);
        card = await Card(work);
        Assert.Equal(["yes", "always-machine", "no", "never-machine"], card.Acts.Select(x => x.Verb).Where(v => !v.Contains(':')));
        await Press(work, card, "always-machine");
        Assert.Equal(Outcome.Pass, (await asked.WaitAsync(Guard)).Outcome);
        Assert.Equal((Outcome.Pass, false), await Acted(work.ActAsync(Run("make docs"), by, Ct)));   // the always took the ask's place
    }

    [Fact]
    public async Task A_reviewer_cast_after_the_ask_whose_answer_would_not_take_effect_is_neither_shown_nor_written()
    {
        using var s = new Scratch();
        var work = s.Work();
        await work.Access.SetAsync(new Rule("assistant", Call.Run, "make docs", "machine", null, Effect.Ask, "root", default, ""), work.Actors.Root, Ct);   // the machine's ask of root outranks any review below it
        var asking = work.ActAsync(new ActAsk(Call.Run, new RepoId("r"), "asks to run make docs", "stub", TimeSpan.FromMinutes(5), "make docs") { Parts = [p => p == "make docs"], Patterns = ["make docs"] }, Assistant(work), Ct);
        var card = await Card(work);
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), """{"roles":[{"role":"supervisor","place":"machine","agent":"claude","account":"any"}]}""");   // cast after the card was drawn
        await work.RevisitAsync(Ct);
        card = await Card(work);
        Assert.DoesNotContain(card.Acts.Select(x => x.Verb), v => v.StartsWith("always-repository:", StringComparison.Ordinal));   // beneath the machine's ask: no change
        Assert.Contains("always-machine:supervisor", card.Acts.Select(x => x.Verb));   // replacing it does change who decides
        var refused = await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(card.Id, "always-repository:supervisor", null, card.Version, work.Actors.Root), Ct);
        Assert.Equal("work.refused.verb", refused.Refusal!.Key);
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Place == "machine/r");
        await Press(work, card, "no");
        await asking.WaitAsync(Guard);
    }

    static async Task<(Outcome, bool)> Acted(Task<Acted> acting) => await acting.WaitAsync(Guard) is var acted ? (acted.Outcome, acted.Answered is not null) : default;

    [Fact]
    public async Task A_time_grant_allows_until_its_end_and_the_same_act_after_it_is_a_card_that_says_the_earlier_permission_ended()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        var work = s.Work(clock);
        var by = Assistant(work);
        var start = clock.Now;

        var first = work.ActAsync(Closing("r"), by, Ct);
        await Press(work, await Card(work), "for-60");
        Assert.Equal(Outcome.Pass, (await first.WaitAsync(Guard)).Outcome);
        Assert.Equal(start.AddHours(1), work.Access.Standing().Rules.Single(r => r.Act == Acts.Close).Until);
        clock.Now = start.AddMinutes(59);
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Closing("r"), by, Ct).WaitAsync(Guard)).Outcome);   // no card

        clock.Now = start.AddMinutes(61);
        var later = work.ActAsync(Closing("r"), by, Ct);
        var card = await Card(work);
        Assert.Equal(("work.permission.detail.bare.ended", start.AddHours(1)), (card.Detail!.Words!.Key, card.Detail.Words.Times!["until"]));
        await Press(work, card, "no");
        await later.WaitAsync(Guard);
    }

    [Fact]
    public async Task A_part_is_found_again_only_under_the_said_it_was_asked_in_so_a_later_turn_opens_anew_and_a_builders_reask_after_its_exit_finds_its_part()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);
        var (first, later) = (await work.SayAsync("one", work.Actors.Root, Ct), await work.SayAsync("two", work.Actors.Root, Ct));
        var from = new SessionId(by.Session);
        Task<Parted> Ask(SaidId said) => work.PartAsync(new PartAsk(new RepoId("alpha"), "the api", "add it") { Said = said, From = from }, by, Ct);

        var part = (await Ask(first)).Session!;
        Assert.Equal(part, (await Ask(first)).Session);   // the same turn's re-ask is the one part
        await work.ExitAsync(part, "main@abc123", null, work.Actors.Root, Ct);
        Assert.NotEqual(part, (await Ask(later)).Session);   // a later turn asking the same title opens anew, never reuses the exited part

        var said = await work.SayAsync("build", work.Actors.Root, Ct);
        var asker = await work.Opened(said, new RepoId("alpha"), "the thing", "build it");
        var made = await work.Part(asker, new RepoId("beta"), "the docs", "write them");
        await work.ExitAsync(made, null, "done elsewhere", work.Actors.Root, Ct);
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
        Task<SaidId> Saying() { written++; return work.SayAsync("words", work.Actors.Root, Ct); }
        await work.Access.SetAsync(new Rule("assistant", Call.Part, null, "machine/denied", null, Effect.Deny, null, default, ""), work.Actors.Root, Ct);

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
        await work.Access.SetAsync(new Rule("assistant", Acts.Answer, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Root, Ct);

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
        var said = await work.SayAsync("words", work.Actors.Root, Ct);
        var from = new SessionId(by.Session);
        var part = (await work.PartAsync(new PartAsk(new RepoId("alpha"), "the api", "add it") { Said = said, From = from }, by, Ct)).Session!;
        await work.ExitAsync(part, "main@abc123", null, work.Actors.Root, Ct);

        var restarted = s.Work();
        Assert.Equal([part], restarted.PartsOf(from).Select(p => p.Part));
        Assert.Equal((true, "main@abc123"), (restarted.ExitOf(part).Exited, restarted.ExitOf(part).Landed));
        Assert.Equal("main@abc123", (await restarted.ReplyAsync(part, Ct)).Evidence);
    }
}
