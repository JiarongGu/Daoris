using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class HolderStaleTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task A_late_bind_and_a_late_failure_of_a_holder_the_question_has_moved_past_change_nothing_and_the_new_holders_session_still_answers()
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "casting.json"),
            """{"roles":[{"role":"reader","place":"machine/ws/repo","agent":"claude","account":"any"},{"role":"supervisor","place":"machine/ws","agent":"codex","account":"any"}]}""");
        var clock = new FakeClock();
        var work = new Work(new WorkOptions(s.Path, clock));
        var id = await work.AskAsync(new Question("builder-1", "m", "reader", false, "Sound?", "", "", "", "", clock.Now + TimeSpan.FromHours(1), "run-1") { Place = "machine/ws/repo" }, Ct);
        var first = work.Unanswered().Single().Holder!;

        await work.MoveUpAsync(id, first, "the first holder was refused", Ct);   // runner B moves it
        var second = work.Unanswered().Single().Holder!;
        var s2 = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("reader"));
        await work.BindHolderAsync(id, s2.Id, second, Ct);

        Assert.Equal("work.refused.moved", (await Assert.ThrowsAsync<WorkRefusedException>(() => work.BindHolderAsync(id, "s-1", first, Ct))).Reason.Key);   // runner A, late
        Assert.Equal("work.refused.moved", (await Assert.ThrowsAsync<WorkRefusedException>(() => work.MoveUpAsync(id, first, "late failure", Ct))).Reason.Key);
        Assert.Equal((s2.Id, second), (work.BoundSession(id), work.Unanswered().Single().Holder));

        await work.AnswerAsync(id, Outcome.Pass, "sound", s2, Ct, "t");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await foreach (var answered in work.Answers("builder-1", cts.Token)) { Assert.Equal(s2.Id, answered.By); break; }
    }
}
