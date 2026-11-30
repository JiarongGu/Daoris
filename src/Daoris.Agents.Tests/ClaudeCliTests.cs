using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>Claude's own CLI answers the sign-in status and the usage read (the one use of its native pipe); here it is a script that
/// prints what the CLI is known to print, started as the fleet's configured Claude executable.</summary>
[Trait("Category", "Process")]
public class ClaudeCliTests : IDisposable
{
    const string Script = """
        const args = process.argv.slice(2);
        const say = o => console.log(JSON.stringify(o));
        if (args[0] === 'auth') say({ loggedIn: true, tier: 'max_5x', home: process.env.CLAUDE_CONFIG_DIR });
        else require('readline').createInterface({ input: process.stdin }).on('line', line => {
          const m = JSON.parse(line);
          if (m.request && m.request.subtype === 'get_usage')
            say({ type: 'control_response', response: { subtype: 'success', request_id: m.request_id,
              response: { five_hour: { utilization: 10, resets_at: '2026-12-01T12:00:00Z' } } } });
        });
        """;

    readonly Scratch scratch = new();
    readonly Harness h;

    public ClaudeCliTests()
    {
        var script = scratch.Sub("fake-claude.cjs");
        Directory.CreateDirectory(scratch.Path);
        File.WriteAllText(script, Script);
        h = new Harness(claudeExecutable: script);
    }

    public void Dispose()
    {
        h.Dispose();
        scratch.Dispose();
    }

    [Fact]
    public async Task The_configured_executable_answers_the_sign_in_status_and_the_usage_read()
    {
        var account = h.Accounts.Add(AgentId.ClaudeCode, "a", h.Home("a"));
        Assert.True(await h.Fleet.CheckSignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);

        var used = await h.Fleet.ReadUsageAsync(account, CancellationToken.None);
        Assert.Equal(0.1, Assert.Single(used!.Windows).UsedShare);
    }
}

public class RealAgentTests
{
    [RealFact]
    public async Task Claude_code_under_the_machine_s_own_sign_in_answers_ok_through_its_acp_adapter_and_ends_done()
    {
        using var dir = new Scratch();
        var clock = new Daoris.Kernel.SystemClock();
        var accounts = new Accounts(new Daoris.Kernel.FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new Daoris.Kernel.HeldProcesses(dir.Sub("records"), clock), clock);
        var machine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var account = accounts.Add(AgentId.ClaudeCode, "machine", machine);
        Assert.True(await fleet.CheckSignInAsync(account, CancellationToken.None));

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
