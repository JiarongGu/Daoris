using Daoris.Copies;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class LedgerTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly RepoId Repo = new("alpha");
    static readonly Proof Landed = new(Landing.Landed, "ancestor", "abc123", []);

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
    public async Task Of_two_takers_racing_one_wins()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);

        var results = await Task.WhenAll(work.TakeAsync(quest, "a", Ct), work.TakeAsync(quest, "b", Ct));

        Assert.Single(results, true);
        Assert.Equal(RowState.Working, (await Rows.Of(work, "quest", 1)).Values.Single().State);
    }

    [Fact]
    public async Task A_close_by_an_agents_word_is_refused_and_a_landed_witness_is_done()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);
        await work.TakeAsync(quest, "a", Ct);

        foreach (var word in new[] { Landing.NotLanded, Landing.Unknown })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Done(new Proof(word, "said done", "", [])), Ct));
        Assert.Equal(RowState.Working, (await Rows.Of(work, "quest", 1)).Values.Single().State);

        await work.CloseAsync(quest, new Closing.Done(Landed), Ct);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "quest", 1)).Values.Single().State);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "ask", 1)).Values.Single().State);
    }

    [Fact]
    public async Task Nothing_leaves_a_close()
    {
        using var s = new Scratch();
        var (work, quest) = await Published(s);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Declined(" "), Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.CloseAsync(quest, new Closing.Done(Landed), Ct));   // not taken yet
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
