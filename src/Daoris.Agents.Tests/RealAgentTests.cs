using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

public class RealAgentTests
{
    [RealFact]
    public async Task Claude_code_under_the_machine_s_own_sign_in_answers_ok_through_its_acp_adapter_and_ends_done()
    {
        using var dir = new Scratch();
        var clock = new SystemClock();
        var accounts = new Accounts(new FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new HeldProcesses(dir.Sub("records"), clock), clock);
        var machine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var account = accounts.Add(AgentId.ClaudeCode, "machine", machine);
        Assert.True(await fleet.SignInAsync(account, CancellationToken.None));

        var run = await fleet.StartAsync(new StartRequest(AgentId.ClaudeCode, account, dir.Path, "answer with the word ok", null, null, null, [],
            (_, _) => Task.FromResult(PermissionVerdict.Deny("a smoke test asks for nothing"))), CancellationToken.None);
        var facts = new List<RunFact>();
        await foreach (var fact in run.Facts)
        {
            facts.Add(fact);
            if (fact is TurnEnded) await run.FinishAsync();
        }

        Assert.Contains(facts.OfType<Said>(), s => s.Text.Contains("ok", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(EndKind.Done, facts.OfType<Ended>().Single().Kind);
    }
}
