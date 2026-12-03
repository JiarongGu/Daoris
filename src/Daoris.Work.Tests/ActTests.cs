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

    static ActAsk Configure(string place) => new(Acts.Configure, place, "The Daoris assistant asks to change configuration", "stub", TimeSpan.FromMinutes(5), "set_setting line main");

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

        var once = work.ActAsync(Configure("machine/r"), by, Ct);
        await Press(work, await Card(work), "yes");
        Assert.Equal(Outcome.Pass, (await once.WaitAsync(Guard)).Outcome);

        var again = work.ActAsync(Configure("machine/r"), by, Ct);   // asked again: nothing was remembered
        await Press(work, await Card(work), "no");
        var refused = await again.WaitAsync(Guard);
        Assert.Equal((Outcome.Refused, true), (refused.Outcome, refused.Answered is not null));
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Act == Acts.Configure);
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Configure("machine/r"), work.Actors.Owner, Ct)).Outcome);   // root's own presses never ask
    }

    [Fact]
    public async Task An_always_writes_the_rule_for_its_place_alone_so_the_next_act_there_is_not_asked_another_repository_is_and_a_deny_refuses_with_no_card()
    {
        using var s = new Scratch();
        var work = s.Work();
        var by = Assistant(work);

        var always = work.ActAsync(Configure("machine/r"), by, Ct);
        await Press(work, await Card(work), "always-repository");
        Assert.Equal(Outcome.Pass, (await always.WaitAsync(Guard)).Outcome);
        Assert.Contains(work.Access.Standing().Rules, r => (r.Role, r.Act, r.Place, r.Effect) == ("assistant", Acts.Configure, "machine/r", Effect.Allow));
        Assert.Equal(Outcome.Pass, (await work.ActAsync(Configure("machine/r"), by, Ct).WaitAsync(Guard)).Outcome);   // no card: it came back

        var other = work.ActAsync(Configure("machine/other"), by, Ct);   // a rule at one repository covers no other
        await Press(work, await Card(work), "no");
        Assert.Equal(Outcome.Refused, (await other.WaitAsync(Guard)).Outcome);

        await work.Access.SetAsync(new Rule("assistant", Acts.Configure, null, "machine/z", null, Effect.Deny, null, default, ""), work.Actors.Owner, Ct);
        var denied = await work.ActAsync(Configure("machine/z"), by, Ct).WaitAsync(Guard);
        Assert.Equal(Outcome.Refused, denied.Outcome);
        Assert.Null(denied.Answered);   // nobody was asked
    }
}
