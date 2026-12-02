using Daoris.Kernel;
using Daoris.Work;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>The composition: a role question cast to the stub agent is held by a real read-only run through Agents' inquirer.</summary>
[Trait("Category", "Process")]
public class HolderCompositionTests
{
    [Fact]
    public async Task A_role_question_cast_to_the_stub_is_answered_by_its_read_only_run_with_the_tier_that_ran()
    {
        using var world = new World();
        File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"),
            """{"roles":[{"role":"reader","place":"machine","agent":"stub","account":"any","model":"stub-large"}]}""");
        var question = new Question("builder-1", "sonnet", "reader", false, "stub:say YES composed", "", "", "", "", world.Clock.Now + TimeSpan.FromHours(1), "run-1") { Place = "machine/ws/repo" };

        var id = await world.Work.AskAsync(question, world.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder")), World.Bound);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        var answered = await world.Work.AnsweredAsync(id, cts.Token);

        Assert.Equal((Outcome.Pass, "composed", "stub-large"), (answered.Outcome, answered.Words, answered.Tier));
        Assert.False(string.IsNullOrEmpty(answered.By));
        Assert.Equal("read", File.ReadAllText(Path.Combine(world.StubHome, "mode")));
    }
}
