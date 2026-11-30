using System.Diagnostics;
using System.Text;
using Daoris.Kernel;
using Xunit;
using Xunit.Abstractions;

namespace Daoris.Agents.Tests;

/// <summary>The real programs, under the machine's own sign-in. Skipped unless DAORIS_REAL_AGENTS=1; the programs come from
/// DAORIS_CLAUDE_ACP, DAORIS_CODEX_ACP and DAORIS_CLAUDE_EXECUTABLE (an npm shim names its adapter, never a path written here). Each run
/// is one turn on a one-line task, in a scratch repository, with its own bound.</summary>
[Trait("Category", "Real")]
public class RealAgentTests(ITestOutputHelper output) : IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromMinutes(6);

    readonly Scratch dir = new();

    public void Dispose() => dir.Dispose();

    static string Required(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value : throw new InvalidOperationException($"set {variable} to run the real set");

    static string MachineHome(string folder) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder);

    static string Git(string cwd, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var text = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new TimeoutException("git " + arguments[0]); }
        return process.ExitCode == 0 ? text : throw new InvalidOperationException($"git {arguments[0]} failed: {error.Result}");
    }

    string Repository(string readme)
    {
        var repo = dir.Sub("repo");
        Directory.CreateDirectory(repo);
        Git(repo, "init", "-q");
        File.WriteAllText(Path.Combine(repo, "README.md"), readme);
        Git(repo, "add", "-A");
        Git(repo, "-c", "user.name=scratch", "-c", "user.email=scratch@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "start");
        Git(repo, "config", "user.name", "scratch");
        Git(repo, "config", "user.email", "scratch@example.invalid");
        Git(repo, "config", "commit.gpgsign", "false");
        return repo;
    }

    /// <summary>Runs one turn of a real agent and returns what it said (each message apart), its facts and how it ended.</summary>
    async Task<(List<RunFact> Facts, string Last)> OneTurn(AgentId agent, string program, string home, string? claudeExecutable, string repo, string prompt,
        RunMode mode, PermissionVerdict verdict)
    {
        var clock = new SystemClock();
        var accounts = new Accounts(new FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new HeldProcesses(dir.Sub("records"), clock), clock, new AgentFleetOptions
        {
            Programs = new Dictionary<string, string> { [agent.Value] = program },
            ClaudeExecutable = claudeExecutable,
            OpenTimeout = Bound,
        });
        var account = accounts.Add(agent, "machine", home);
        using var limit = new CancellationTokenSource(Bound);
        Assert.True(await fleet.SignInAsync(account, limit.Token), "the machine's own sign-in is not signed in for " + agent.Value);

        var asks = 0;
        var run = await fleet.StartAsync(new StartRequest(agent, account, repo, prompt, null, null, null, [],
            (ask, _) => { asks++; output.WriteLine($"ask: {ask.Tool}"); return Task.FromResult(verdict); }, mode), limit.Token);
        var facts = new List<RunFact>();
        var last = new StringBuilder();
        try
        {
            await foreach (var fact in run.Facts.WithCancellation(limit.Token))
            {
                facts.Add(fact);
                if (fact is Said said) last.Append(said.Text);
                if (fact is MessageEnded) last.Clear();
                if (fact is TurnEnded) await run.FinishAsync();
            }
        }
        catch (OperationCanceledException) { await run.CancelAsync(); throw; }
        output.WriteLine($"asks: {asks}; facts: {string.Join(", ", facts.Select(f => f.GetType().Name))}");
        foreach (var tier in facts.OfType<TierRan>()) output.WriteLine($"tier: asked={tier.Asked} acknowledged={tier.Acknowledged} ran={tier.Ran}");
        return (facts, last.ToString().Trim());
    }

    [RealFact]
    public async Task Claude_builds_on_a_scratch_repository_commits_ends_its_turn_and_reports_its_tier()
    {
        var repo = Repository("A scratch repository.\n");
        var (facts, _) = await OneTurn(AgentId.ClaudeCode, Required("DAORIS_CLAUDE_ACP"), MachineHome(".claude"), Required("DAORIS_CLAUDE_EXECUTABLE"), repo,
            "Create a file named hello.txt containing the word hello, commit it with git, then end your turn.", RunMode.Build, PermissionVerdict.AllowForRun);

        Assert.Equal(EndKind.Done, facts.OfType<Ended>().Single().Kind);
        Assert.Contains("hello", File.ReadAllText(Path.Combine(repo, "hello.txt")), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, Git(repo, "log", "--oneline").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal("", Git(repo, "status", "--porcelain").Trim());
        var tier = Assert.Single(facts.OfType<TierRan>());
        Assert.False(string.IsNullOrEmpty(tier.Ran), "the tier that ran is not reported");
    }

    [RealFact]
    public async Task Codex_reads_a_scratch_repository_read_only_and_answers_PASS_as_its_last_message()
    {
        var repo = Repository("The word to answer with is PASS.\n");
        var (facts, last) = await OneTurn(AgentId.CodexAcp, Required("DAORIS_CODEX_ACP"), MachineHome(".codex"), null, repo,
            "Read README.md and answer with the word it names and nothing else. Change nothing.", RunMode.Read, PermissionVerdict.AllowOnce);

        Assert.Equal(EndKind.Done, facts.OfType<Ended>().Single().Kind);
        Assert.Equal("PASS", last);
        Assert.Equal("", Git(repo, "status", "--porcelain").Trim());
        Assert.False(string.IsNullOrEmpty(Assert.Single(facts.OfType<TierRan>()).Ran), "the tier that ran is not reported");
    }

    [RealFact]
    public async Task Claude_usage_read_answers_with_the_windows_the_account_holds()
    {
        var clock = new SystemClock();
        var accounts = new Accounts(new FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new HeldProcesses(dir.Sub("records"), clock), clock, new AgentFleetOptions
        {
            Programs = new Dictionary<string, string> { [AgentId.ClaudeCode.Value] = Required("DAORIS_CLAUDE_ACP") },
            ClaudeExecutable = Required("DAORIS_CLAUDE_EXECUTABLE"),
        });
        var account = accounts.Add(AgentId.ClaudeCode, "machine", MachineHome(".claude"));

        var used = await fleet.ReadUsageAsync(account, CancellationToken.None);

        Assert.NotNull(used);
        Assert.Contains(used.Windows, w => w.Window == "five_hour");
        Assert.Contains(used.Windows, w => w.Window == "seven_day");
    }
}
