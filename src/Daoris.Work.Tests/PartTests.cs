using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>A part: the request a session makes of another repository, carried by the bus's one request and its one reply.</summary>
public class PartTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly RepoId Alpha = new("alpha"), Beta = new("beta"), Gamma = new("gamma");

    static async Task<(Work Work, QuestId Asker)> Asker(Scratch s)
    {
        var work = s.Work();
        var ask = await work.AskAsync("Make the thing", [new Requirement("it works", null)], Ct);
        return (work, await work.PublishAsync(ask, Alpha, "the thing", "build it", Ct));
    }

    [Fact]
    public async Task A_part_is_a_taken_quest_of_the_askers_ask_with_one_open_request_of_its_own_kind_asked_again_it_is_the_same_and_its_close_is_the_reply_with_the_landed_reference_or_the_reason()
    {
        using var s = new Scratch();
        var (work, asker) = await Asker(s);

        var part = await work.AskPartAsync(asker, Beta, "the api", "add it", "lines", Ct);
        Assert.Equal(part, await work.AskPartAsync(asker, Beta, " The API ", "again", "lines", Ct));
        Assert.Equal(part, work.PartOf(asker, Beta, "the api"));
        Assert.Equal([(part, Beta)], work.Held("lines"));   // taken as it is published: a start cut short is found at the next host
        var request = work.Bus.Find("part", part.Value)!;
        Assert.Equal(asker.Value, request.Asked.Session);
        Assert.Null(request.End);
        Assert.Single(work.Bus.Unended());   // asked again opened nothing

        await work.CloseAsync(part, new Closing.Done(new BoundWitness(part, "main", "abc123", Landing.Landed)), Ct);
        var reply = await work.ReplyAsync(part, Ct);
        Assert.Equal((Outcome.Pass, "main@abc123"), (reply.Outcome, reply.Evidence));

        var declined = await work.AskPartAsync(asker, Gamma, "the docs", "write them", "lines", Ct);
        await work.CloseAsync(declined, new Closing.Declined("nobody can review it"), Ct);
        var gaveUp = await work.ReplyAsync(declined, Ct);
        Assert.Equal(Outcome.Refused, gaveUp.Outcome);
        Assert.Null(gaveUp.Evidence);
        Assert.Equal("nobody can review it", gaveUp.Words);   // the asker's word says "given up" once
    }

    [Fact]
    public async Task A_part_is_refused_where_it_would_close_a_cycle_through_its_chain_and_a_title_another_quest_has_is_refused_before_it_is_asked()
    {
        using var s = new Scratch();
        var (work, asker) = await Asker(s);
        var beta = await work.AskPartAsync(asker, Beta, "the api", "add it", "lines", Ct);
        var gamma = await work.AskPartAsync(beta, Gamma, "the store", "add it", "lines", Ct);

        string Refusal(QuestId from, RepoId repo, string title) => Assert.Throws<WorkRefusedException>(() => work.PartOf(from, repo, title)).Reason.Key;
        Assert.Equal("work.refused.cycle", Refusal(gamma, Alpha, "back to the first"));   // through its chain, back into the session that asked it
        Assert.Equal("work.refused.cycle", Refusal(gamma, Beta, "back to the second"));
        Assert.Null(work.PartOf(gamma, new RepoId("delta"), "somewhere new"));
        Assert.Equal("work.refused.title", Refusal(gamma, new RepoId("delta"), "the thing"));
        Assert.Equal(1, work.Bus.Unended().Count(r => r.Asked.Session == beta.Value));   // a refusal opened no request
    }

    static BoundWitness Landed(QuestId part, string tip = "abc123") => new(part, "main", tip, Landing.Landed);

    [Fact]
    public async Task A_kill_between_the_quest_and_its_request_is_mended_when_the_reply_is_awaited_and_a_close_cut_short_after_the_ledger_is_finished_by_its_retry()
    {
        using var s = new Scratch();
        var (work, asker) = await Asker(s);
        var killed = await new Ledger(s.Path, new FakeClock()).PublishAsync(null, "beta", "the api", "x", Ct, asker, "lines");   // the quest was written, its request never opened
        var again = s.Work();
        var waiting = again.ReplyAsync(killed, Ct);
        await again.CloseAsync(killed, new Closing.Done(Landed(killed)), Ct);
        Assert.Equal("main@abc123", (await waiting.WaitAsync(TimeSpan.FromSeconds(30))).Evidence);

        var part = await work.AskPartAsync(asker, Gamma, "the store", "x", "lines", Ct);
        await new Ledger(s.Path, new FakeClock()).CloseAsync(part, new Closing.Done(Landed(part, "def456")), Ct);   // the ledger closed, the request still open
        var restarted = s.Work();
        await restarted.CloseAsync(part, new Closing.Done(Landed(part, "def456")), Ct);   // the retry finishes it
        Assert.Equal("main@def456", (await restarted.ReplyAsync(part, Ct)).Evidence);
    }

    [Fact]
    public async Task A_close_that_differs_from_the_one_the_ledger_recorded_is_refused_not_taken_for_the_retry_of_it()
    {
        using var s = new Scratch();
        var (work, asker) = await Asker(s);
        var part = await work.AskPartAsync(asker, Beta, "the api", "x", "lines", Ct);
        await new Ledger(s.Path, new FakeClock()).CloseAsync(part, new Closing.Done(Landed(part)), Ct);   // landed, and the kill came before the request ended
        var restarted = s.Work();
        var key = (await Assert.ThrowsAsync<WorkRefusedException>(() => restarted.CloseAsync(part, new Closing.Declined("stopped"), Ct))).Reason.Key;
        Assert.Equal("work.refused.closed", key);   // the owner's stop is not the landing's close
        await restarted.CloseAsync(part, new Closing.Done(Landed(part)), Ct);   // the same close is its retry
        Assert.Equal("main@abc123", (await restarted.ReplyAsync(part, Ct)).Evidence);
    }

    [Fact]
    public async Task A_part_not_answered_by_its_term_is_a_timed_out_reply_once_and_asked_for_again_its_landing_is_the_next_reply()
    {
        using var s = new Scratch();
        var (work, asker) = await Asker(s);
        var part = await work.AskPartAsync(asker, Beta, "the api", "x", "lines", Ct);
        work.Bus.End(work.Bus.Find("part", part.Value)!.Id, Outcome.TimedOut, "no answer came by its deadline", work.Actors.Owner);

        Assert.Equal(Outcome.TimedOut, (await work.ReplyAsync(part, Ct)).Outcome);
        var next = work.ReplyAsync(part, Ct);   // the part may still be running: its next reply is awaited
        Assert.False(next.IsCompleted);
        await work.CloseAsync(part, new Closing.Done(Landed(part)), Ct);
        Assert.Equal("main@abc123", (await next.WaitAsync(TimeSpan.FromSeconds(30))).Evidence);
    }
}
