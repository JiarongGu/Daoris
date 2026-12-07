using System.Diagnostics;
using System.Text;
using Daoris.Kernel;
using Xunit;
using Xunit.Abstractions;

namespace Daoris.Drivers.Tests;

/// <summary>The real programs, under the machine's own sign-in. Skipped unless DAORIS_REAL_AGENTS=1; the programs come from
/// the toolchain of the home DAORIS_HOME names (what `agent update` installed there; a path is never written here). Each run is one turn on a one-line task, in a scratch repository, with its own bound.</summary>
[Trait("Category", "Real")]
public class RealAgentTests(ITestOutputHelper output) : IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromMinutes(6);

    readonly Scratch dir = new();

    public void Dispose() => dir.Dispose();

    static string Required(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value : throw new InvalidOperationException($"set {variable} to run the real set");

    static Toolchain Installed() => new(Required("DAORIS_HOME"));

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
    async Task<(List<RunFact> Facts, string Last)> OneTurn(AgentId agent, string home, string repo, string prompt,
        RunMode mode, PermissionVerdict verdict)
    {
        var clock = TimeProvider.System;
        var accounts = new Accounts(new FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new HeldProcesses(dir.Sub("records")), clock, new AgentFleetOptions
        {
            Toolchain = Installed(),
            OpenTimeout = Bound,
        });
        var account = accounts.Add(agent, home);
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
        var (facts, _) = await OneTurn(AgentId.ClaudeCode, MachineHome(".claude"), repo,
            "Create a file named hello.txt containing the word hello, commit it with git, then end your turn.", RunMode.Own, PermissionVerdict.AllowOnce);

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
        var (facts, last) = await OneTurn(AgentId.CodexAcp, MachineHome(".codex"), repo,
            "Read README.md and answer with the word it names and nothing else. Change nothing.", RunMode.Read, PermissionVerdict.AllowOnce);

        Assert.Equal(EndKind.Done, facts.OfType<Ended>().Single().Kind);
        Assert.Equal("PASS", last);
        Assert.Equal("", Git(repo, "status", "--porcelain").Trim());
        Assert.False(string.IsNullOrEmpty(Assert.Single(facts.OfType<TierRan>()).Ran), "the tier that ran is not reported");
    }

    [RealFact]
    public async Task Claude_usage_read_answers_with_the_windows_the_account_holds()
    {
        var clock = TimeProvider.System;
        var accounts = new Accounts(new FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new HeldProcesses(dir.Sub("records")), clock, new AgentFleetOptions
        {
            Toolchain = Installed(),
        });
        var account = accounts.Add(AgentId.ClaudeCode, MachineHome(".claude"));

        var used = await fleet.ReadUsageAsync(account, CancellationToken.None);

        Assert.NotNull(used);
        Assert.Contains(used.Windows, w => w.Length == WindowUse.FiveHours);
        Assert.Contains(used.Windows, w => w.Length == WindowUse.Week);
    }

    /// <summary>Flip 6 (D404): ends a run as parking does (a finish at the settle), resumes its conversation on the same account and asks what it was told. A measurement:
    /// the cache share of the resumed turn is reported, never asserted; that the resumed agent holds its last turn is.</summary>
    async Task Flip6(AgentId agent, string home, string name, int defaultN)
    {
        var n = int.TryParse(Environment.GetEnvironmentVariable("DAORIS_FLIP6_N"), out var given) && given > 0 ? given : defaultN;
        var clock = TimeProvider.System;
        var accounts = new Accounts(new FileStore(dir.Sub("store")), clock);
        using var fleet = new AgentFleet(accounts, new HeldProcesses(dir.Sub("records")), clock, new AgentFleetOptions { Toolchain = Installed(), OpenTimeout = Bound });
        var account = accounts.Add(agent, home);
        using (var signin = new CancellationTokenSource(Bound))
            Assert.True(await fleet.SignInAsync(account, signin.Token), "the machine's own sign-in is not signed in for " + agent.Value);
        var repo = Repository("A scratch repository.\n");

        async Task<(string Conversation, string Said, Tokens? Spent)> Turn(string prompt, string? resume)
        {
            using var limit = new CancellationTokenSource(Bound);
            var run = await fleet.StartAsync(new StartRequest(agent, account, repo, prompt, null, null, resume, [],
                (_, _) => Task.FromResult(PermissionVerdict.AllowOnce), RunMode.Own), limit.Token);
            var last = new StringBuilder();
            Tokens? spent = null;
            try
            {
                await foreach (var fact in run.Facts.WithCancellation(limit.Token))
                {
                    if (fact is Said said) last.Append(said.Text);
                    if (fact is MessageEnded) last.Clear();
                    if (fact is TurnTokens t) spent = spent is null ? t.Turn : spent.Plus(t.Turn);
                    if (fact is TurnEnded) await run.FinishAsync();
                }
            }
            catch (OperationCanceledException) { await run.CancelAsync(); throw; }
            return (run.Conversation, last.ToString().Trim(), spent);
        }

        var recalled = 0;
        var shares = new List<double>();
        for (var i = 1; i <= n; i++)
        {
            var word = "w" + Guid.NewGuid().ToString("N")[..8];
            var first = await Turn($"Remember the word {word}. Reply with only: noted.", null);
            var second = await Turn("What word did I ask you to remember? Reply with only the word.", first.Conversation);
            var hit = second.Said.Contains(word, StringComparison.OrdinalIgnoreCase);
            if (hit) recalled++;
            var share = second.Spent is { } s && s.Input + s.Cached > 0 ? (double)s.Cached / (s.Input + s.Cached) : double.NaN;
            if (!double.IsNaN(share)) shares.Add(share);
            output.WriteLine($"run {i}: turn1 {first.Spent}; turn2 {second.Spent}; cache share {share:P1}; recalled {hit}; answer '{second.Said}'");
        }
        output.WriteLine($"flip6 {name}: n={n} recall={recalled}/{n} cache={(shares.Count == 0 ? "n/a" : $"{shares.Min():P0}..{shares.Max():P0}")}");
        Assert.Equal(n, recalled);
    }

    [RealFact]
    public Task Claude_resumed_after_its_process_ends_hits_the_cache_and_recalls_its_last_turn() => Flip6(AgentId.ClaudeCode, Flip6Home("CLAUDE", ".claude"), "claude", 3);

    [RealFact]
    public Task Codex_resumed_after_its_process_ends_hits_the_cache_and_recalls_its_last_turn() => Flip6(AgentId.CodexAcp, Flip6Home("CODEX", ".codex"), "codex", 1);

    /// <summary>The account home flip 6 runs on: a Daoris account's own folder where `DAORIS_FLIP6_<KIND>_HOME` names one, else the machine's own sign-in.</summary>
    static string Flip6Home(string kind, string machine) => Environment.GetEnvironmentVariable($"DAORIS_FLIP6_{kind}_HOME") is { Length: > 0 } home ? home : MachineHome(machine);
}
