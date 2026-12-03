using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class LedgerTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly RepoId Repo = new("alpha");

    static async Task<(Work Work, SaidId Said, SessionId Session)> Opened(Scratch s, FakeClock? clock = null)
    {
        var work = s.Work(clock);
        var said = await work.SayAsync("Make the thing, 做好它", work.Actors.Owner, Ct);
        return (work, said, await work.OpenAsync(said, Repo, "the thing", "build it", Ct));
    }

    [Fact]
    public async Task Words_are_kept_verbatim_opening_makes_an_open_session_of_a_title_no_other_has_and_a_question_about_else_sends_the_said_row_no_more()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        var (work, said, session) = await Opened(s, clock);

        var row = (await Rows.Of(work, "ask", 1)).Values.Single();
        Assert.Equal(("Make the thing, 做好它", clock.Now), (row.Title.Authored, row.Evidence.AsOf));
        Assert.Equal([$"quest/{session.Value}"], row.Children);
        var open = (await Rows.Of(work, "quest", 1))[$"quest/{session.Value}"];
        Assert.Equal(("the thing", RowState.Working, null), (open.Title.Authored, open.State, open.WaitsOn));   // nobody takes a session: it is open until it exits
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.OpenAsync(said, Repo, " The Thing ", "again", Ct));   // one title is one session
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var asks = work.Rows.Single(r => r.Kind == "ask").Watch(bound.Token).GetAsyncEnumerator(bound.Token);
        Assert.True(await asks.MoveNextAsync());
        clock.Now += TimeSpan.FromHours(1);
        await work.AskAsync(new Question("t", "m", "reader", false, "else?", "", "", "", "", clock.Now.AddHours(1), "elsewhere"), Ct);
        var next = await work.SayAsync("a second thing", work.Actors.Owner, Ct);
        Assert.True(await asks.MoveNextAsync());
        Assert.Equal($"ask/{next.Value}", ((Upserted)asks.Current).Row.Id);   // the unchanged said row was not sent again
    }

    [Fact]
    public async Task A_session_opened_and_never_started_is_open_after_a_restart_and_stays_so_until_it_exits()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);   // the host ended before anything took it: no line, no take
        work.Dispose();

        var again = s.Work();
        Assert.Equal([(session, Repo)], again.Open());
        Assert.Equal(RowState.Working, (await Rows.Of(again, "quest", 1)).Values.Single().State);
        await again.ExitAsync(session, null, "not wanted", Ct);
        Assert.Empty(again.Open());
    }

    [Fact]
    public async Task An_exit_on_a_reference_that_is_no_line_at_a_tip_is_refused_and_a_landed_one_ends_the_session_and_its_said()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);

        foreach (var bad in new[] { "abc123", "main@", "@abc123", " " })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, bad, null, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, "main@abc123", "and a reason", Ct));   // landed or given up, never both
        Assert.Equal(("the thing", "build it", "Make the thing, 做好它"), work.QuestOf(session));   // read from the ledger
        Assert.Equal(RowState.Working, (await Rows.Of(work, "quest", 1)).Values.Single().State);

        await work.ExitAsync(session, "main@abc123", null, Ct);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "quest", 1)).Values.Single().State);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "ask", 1)).Values.Single().State);
    }

    [Fact]
    public async Task The_same_landed_reference_never_exits_two_sessions()
    {
        using var s = new Scratch();
        var (work, said, session) = await Opened(s);
        var other = await work.OpenAsync(said, Repo, "second", "x", Ct);

        await work.ExitAsync(session, "main@abc123", null, Ct);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(other, "main@abc123", null, Ct));
        await work.ExitAsync(other, "main@def456", null, Ct);
    }

    [Fact]
    public async Task The_same_exit_twice_is_one_a_different_one_is_refused_and_a_reason_is_never_blank()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, null, " ", Ct));

        await work.ExitAsync(session, null, "not ours", Ct);
        await work.ExitAsync(session, null, "not ours", Ct);
        Assert.Equal("work.refused.closed", (await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, null, "again", Ct))).Reason.Key);
        Assert.Equal("work.refused.closed", (await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, "main@abc123", null, Ct))).Reason.Key);
        var row = (await Rows.Of(work, "quest", 1)).Values.Single();
        Assert.Equal(RowState.Off, row.State);
        Assert.Equal("not ours", row.Detail!.Authored);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(new SessionId("s-nobody"), null, "x", Ct));
    }

    [Fact]
    public async Task A_session_that_exits_with_nothing_to_land_is_done_and_a_home_of_the_old_two_logs_is_not_read()
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "asks.jsonl"), """{"seq":1,"at":"2026-01-01T00:00:00+00:00","fact":{"type":"asked","ask":"a-old","words":"old","requirements":[]}}""" + Environment.NewLine);
        File.WriteAllText(Path.Combine(s.Path, "quests.jsonl"), """{"seq":1,"at":"2026-01-01T00:00:00+00:00","fact":{"type":"published","quest":"q-old","ask":"a-old","repo":"r","title":"T","brief":"B","who":"lines"}}""" + Environment.NewLine);
        var (work, _, session) = await Opened(s);

        Assert.Equal([session], work.Open().Select(o => o.Session));   // the old quest is nobody's to restart
        Assert.Equal("Make the thing, 做好它", (await Rows.Of(work, "ask", 1)).Values.Single().Title.Authored);   // the old ask is no said
        await work.ExitAsync(session, null, null, Ct);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "quest", 1)).Values.Single().State);
        Assert.True(File.Exists(Path.Combine(s.Path, "ledger.jsonl")));
    }
}
