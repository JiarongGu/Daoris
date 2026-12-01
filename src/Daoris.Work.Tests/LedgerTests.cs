using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class LedgerTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly RepoId Repo = new("alpha");
    static BoundWitness Landed(QuestId q, string tip = "abc123") => new(q, "main", tip, Landing.Landed);

    static async Task<(Work Work, QuestId Quest)> Published(Scratch s, string words = "Make the thing, 做好它")
    {
        var work = s.Work();
        var ask = await work.AskAsync(words, [new Requirement("it works", "a green test")], Ct);
        return (work, await work.PublishAsync(ask, Repo, "the thing", "build it", Ct));
    }

    [Fact]
    public async Task An_ask_keeps_the_owners_words_verbatim_and_publishing_it_makes_an_open_quest()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);

        var ask = (await Rows.Of(work, "ask", 1)).Values.Single();
        Assert.Equal("Make the thing, 做好它", ask.Title.Authored);
        Assert.Equal([$"quest/{quest.Value}"], ask.Children);
        var row = (await Rows.Of(work, "quest", 1))[$"quest/{quest.Value}"];
        Assert.Equal("the thing", row.Title.Authored);
        Assert.Equal(RowState.Waiting, row.State);
    }

    [Fact]
    public async Task One_title_is_one_quest()
    {
        using var s = new Scratch();
        var (work, _) = await Published(s);
        var ask = new AskId((await Rows.Of(work, "ask", 1)).Keys.Single()[4..]);

        await Assert.ThrowsAsync<WorkRefusedException>(() => work.PublishAsync(ask, Repo, " The Thing ", "again", Ct));
    }

    [Fact]
    public async Task Of_two_takers_racing_one_wins_and_the_winner_taking_again_is_told_it_holds_the_quest()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);

        var results = await Task.WhenAll(work.TakeAsync(quest, "a", Ct), work.TakeAsync(quest, "b", Ct));

        Assert.Single(results, true);
        var winner = results[0] ? "a" : "b";
        Assert.True(await work.TakeAsync(quest, winner, Ct));   // a start heard again goes on with what it holds
        Assert.False(await work.TakeAsync(quest, winner == "a" ? "b" : "a", Ct));
        Assert.Equal([(quest, Repo)], work.Held(winner));   // what a restart starts again where its start was cut short
        Assert.Empty(work.Held(winner == "a" ? "b" : "a"));
        Assert.Equal(RowState.Working, (await Rows.Of(work, "quest", 1)).Values.Single().State);
    }

    [Fact]
    public async Task A_close_by_an_agents_word_is_refused_and_a_landed_witness_is_done()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);
        await work.TakeAsync(quest, "a", Ct);

        foreach (var word in new[] { Landing.NotLanded, Landing.Unknown })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Done(new BoundWitness(quest, "main", "abc123", word)), Ct));
        Assert.Equal(RowState.Working, (await Rows.Of(work, "quest", 1)).Values.Single().State);

        await work.CloseAsync(quest, new Closing.Done(Landed(quest)), Ct);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "quest", 1)).Values.Single().State);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "ask", 1)).Values.Single().State);
    }

    [Fact]
    public async Task A_witness_must_name_its_quest_carry_a_line_and_tip_and_close_only_one_quest()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);
        var other = await work.PublishAsync(new AskId((await Rows.Of(work, "ask", 1)).Keys.Single()[4..]), Repo, "second", "x", Ct);
        await work.TakeAsync(quest, "a", Ct);
        await work.TakeAsync(other, "a", Ct);

        foreach (var bad in new[] { Landed(other), Landed(quest, ""), Landed(quest) with { Line = "" } })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Done(bad), Ct));

        await work.CloseAsync(quest, new Closing.Done(Landed(quest)), Ct);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(other, new Closing.Done(Landed(other)), Ct));   // the same line and tip
        await work.CloseAsync(other, new Closing.Done(Landed(other, "def456")), Ct);
    }

    [Fact]
    public async Task Nothing_leaves_a_close()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Declined(" "), Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Done(Landed(quest)), Ct));   // not taken yet
        await work.CloseAsync(quest, new Closing.Declined("not ours"), Ct);

        Assert.False(await work.TakeAsync(quest, "a", Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Declined("again"), Ct));
        var row = (await Rows.Of(work, "quest", 1)).Values.Single();
        Assert.Equal(RowState.Off, row.State);
        Assert.Equal("not ours", row.Detail!.Authored);
    }

    [Fact]
    public async Task A_fresh_instance_over_the_same_home_folds_the_same_states()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);
        await work.TakeAsync(quest, "a", Ct);

        var again = s.Work();
        Assert.False(await again.TakeAsync(quest, "b", Ct));
        Assert.Equal(RowState.Working, (await Rows.Of(again, "quest", 1)).Values.Single().State);
    }
}
