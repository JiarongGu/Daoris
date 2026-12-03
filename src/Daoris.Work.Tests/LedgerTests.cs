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
        return (work, said, await work.Opened(said, Repo, "the thing", "build it"));
    }

    [Fact]
    public async Task Words_are_kept_verbatim_opening_makes_an_open_session_of_a_title_no_other_has_and_a_question_about_else_sends_the_said_row_no_more()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        var (work, said, session) = await Opened(s, clock);

        var row = (await Rows.Of(work, "ask", 1)).Values.Single();
        Assert.Equal(("Make the thing, 做好它", clock.Now), (row.Title.Authored, row.Evidence.AsOf));
        Assert.Equal([$"session/{session.Value}"], row.Children);
        var open = (await Rows.Of(work, "session", 1))[$"session/{session.Value}"];
        Assert.Equal(("the thing", RowState.Working, null), (open.Title.Authored, open.State, open.WaitsOn));   // nobody takes a session: it is open until it exits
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
    public async Task The_opening_and_the_exit_of_a_session_each_record_the_actor_that_did_it()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);
        var closer = work.Actors.Mint(ActorKind.Job, null, new ActorScope("lines"));

        await work.ExitAsync(session, null, "not wanted", closer, Ct);

        var facts = new FactLog<LedgerFact>(s.Path, "ledger", new FakeClock()).Read().Select(e => e.Fact).ToList();
        Assert.Equal((work.Actors.Owner.Id, closer.Id), (facts.Single(f => f.Type == "opened").By, facts.Single(f => f.Type == "exited").By));
    }

    [Fact]
    public async Task A_session_opened_and_never_started_is_open_after_a_restart_and_stays_so_until_it_exits()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);   // the host ended before anything took it: no line, no take
        work.Dispose();

        var again = s.Work();
        Assert.Equal([(session, Repo)], again.Open());
        Assert.Equal(RowState.Working, (await Rows.Of(again, "session", 1)).Values.Single().State);
        await again.ExitAsync(session, null, "not wanted", again.Actors.Owner, Ct);
        Assert.Empty(again.Open());
    }

    [Fact]
    public async Task An_exit_on_a_reference_that_is_no_line_at_a_tip_is_refused_and_a_landed_one_ends_the_session_and_its_said()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);

        foreach (var bad in new[] { "abc123", "main@", "@abc123", " " })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, bad, null, work.Actors.Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, "main@abc123", "and a reason", work.Actors.Owner, Ct));   // landed or given up, never both
        Assert.Equal(new SessionWords("the thing", "build it", "Make the thing, 做好它"), work.WordsOfSessions()[session.Value]);   // read from the ledger
        Assert.Equal(RowState.Working, (await Rows.Of(work, "session", 1)).Values.Single().State);

        await work.ExitAsync(session, "main@abc123", null, work.Actors.Owner, Ct);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "session", 1)).Values.Single().State);
        Assert.Equal(RowState.Done, (await Rows.Of(work, "ask", 1)).Values.Single().State);
    }

    [Fact]
    public async Task The_same_landed_reference_never_exits_two_sessions()
    {
        using var s = new Scratch();
        var (work, said, session) = await Opened(s);
        var other = await work.Opened(said, Repo, "second", "x");

        await work.ExitAsync(session, "main@abc123", null, work.Actors.Owner, Ct);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(other, "main@abc123", null, work.Actors.Owner, Ct));
        await work.ExitAsync(other, "main@def456", null, work.Actors.Owner, Ct);
    }

    [Fact]
    public async Task The_same_exit_twice_is_one_a_different_one_is_refused_and_a_reason_is_never_blank()
    {
        using var s = new Scratch();
        var (work, _, session) = await Opened(s);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, null, " ", work.Actors.Owner, Ct));

        await work.ExitAsync(session, null, "not ours", work.Actors.Owner, Ct);
        await work.ExitAsync(session, null, "not ours", work.Actors.Owner, Ct);
        Assert.Equal("work.refused.closed", (await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, null, "again", work.Actors.Owner, Ct))).Reason.Key);
        Assert.Equal("work.refused.closed", (await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(session, "main@abc123", null, work.Actors.Owner, Ct))).Reason.Key);
        var row = (await Rows.Of(work, "session", 1)).Values.Single();
        Assert.Equal(RowState.Off, row.State);
        Assert.Equal("not ours", row.Detail!.Authored);
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ExitAsync(new SessionId("s-nobody"), null, "x", work.Actors.Owner, Ct));
    }

    [Fact]
    public async Task Words_said_at_a_repository_open_one_session_there_at_once_titled_by_their_first_line_cut_at_its_width_the_words_its_brief_its_start_handed_on_and_nobody_asked()
    {
        using var s = new Scratch();
        var started = new List<(SessionId, RepoId)>();
        var work = s.Work(start: (session, repo) => started.Add((session, repo)));
        var words = "Add b.txt to the repo\nthen say so";
        var said = await work.SayAsync(words, work.Actors.Owner, Ct);

        var session = (await work.PartAsync(PartAsk.OfWords(Repo, said, words), work.Actors.Owner, Ct)).Session!;

        var open = (await Rows.Of(work, "session", 1))[$"session/{session.Value}"];
        Assert.Equal(("Add b.txt to the repo", words), (open.Title.Authored, open.Detail!.Authored));
        Assert.Equal([(session, Repo)], started);
        Assert.Empty(work.Bus.Unended());   // no question, and no request nobody would hear
        Assert.Equal("Add b.txt", PartAsk.OfWords(Repo, said, "\n \nAdd b.txt\nmore").Title);   // the first line that has words
        Assert.Equal("fix the docs" + string.Concat(Enumerable.Repeat(" carefully", 6)) + "…", PartAsk.OfWords(Repo, said, "fix the docs" + string.Concat(Enumerable.Repeat(" carefully", 12))).Title);   // a long line is cut at a word and says so
        Assert.Equal("修复 " + new string('页', 37) + "…", PartAsk.OfWords(Repo, said, "修复 " + new string('页', 60)).Title);   // a wide one by its width, never at an early space
    }

    [Fact]
    public async Task The_same_words_said_twice_are_two_sessions_of_one_title_each()
    {
        using var s = new Scratch();
        var work = s.Work();
        var sessions = new List<SessionId>();
        for (var i = 0; i < 2; i++)
        {
            var said = await work.SayAsync("Add b.txt", work.Actors.Owner, Ct);
            sessions.Add((await work.PartAsync(PartAsk.OfWords(Repo, said, "Add b.txt"), work.Actors.Owner, Ct)).Session!);
        }

        Assert.NotEqual(sessions[0], sessions[1]);
        Assert.Equal(["Add b.txt", "Add b.txt"], (await Rows.Of(work, "session", 2)).Values.Select(r => r.Title.Authored));
    }
}
