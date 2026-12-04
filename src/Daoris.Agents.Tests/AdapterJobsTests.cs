using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>The installs and updates the provider list presses: the toolchain's own update of one kind, one at a time, with its cancel and its failure said in words.</summary>
[Trait("Category", "Process")]
public class AdapterJobsTests : IDisposable
{
    static readonly AgentId Claude = AgentId.ClaudeCode, Codex = AgentId.CodexAcp;

    readonly Scratch dir = new();
    readonly Published registry;
    readonly Toolchain toolchain;
    readonly HeldProcesses held;
    readonly FakeClock clock = new();

    public AdapterJobsTests()
    {
        registry = new Published(dir.Sub("registry"));
        toolchain = new Toolchain(dir.Sub("home"));
        held = new HeldProcesses(dir.Sub("records"));
    }

    public void Dispose() => dir.Dispose();

    AdapterJobs Jobs(IToolInstaller? installer = null, Action<string>? log = null) =>
        new(new ToolchainUpdater(toolchain, installer ?? new FolderRegistry(dir.Sub("registry")), held, clock, TimeSpan.FromSeconds(30)), toolchain, clock, log ?? (line => said.Add(line)));

    readonly List<string> said = [];

    [Fact]
    public async Task An_install_runs_the_toolchain_update_of_that_kind_alone_shows_itself_while_it_runs_and_leaves_its_version()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Codex, "2.0.0");
        var jobs = Jobs();
        var changes = 0;
        jobs.Changed += () => Interlocked.Increment(ref changes);
        Assert.Null(jobs.VersionOf(Claude));

        var running = jobs.Start(Claude, update: false);
        Assert.Equal((false, clock.Now), (jobs.Of(Claude)!.Update, jobs.Of(Claude)!.Began));   // said at once, before the install ends
        await running.WaitAsync(Harness.Guard);
        Assert.True(jobs.VersionOf(Claude) is not null, string.Join("; ", said));

        Assert.Equal(("1.0.0", null, null), (jobs.VersionOf(Claude), jobs.Of(Claude), jobs.VersionOf(Codex)));   // the other kind is untouched
        Assert.True(changes >= 2);   // at its start and at its end
    }

    [Fact]
    public async Task An_update_runs_the_toolchain_update_for_that_kind_to_the_latest_version_and_keeps_the_one_it_replaces()
    {
        registry.Version(Published.Claude, "1.0.0");
        var jobs = Jobs();
        await jobs.Start(Claude, update: false).WaitAsync(Harness.Guard);
        registry.Version(Published.Claude, "1.1.0");

        await jobs.Start(Claude, update: true).WaitAsync(Harness.Guard);

        Assert.Equal(("1.1.0", "1.0.0", null), (jobs.VersionOf(Claude), toolchain.Entry(Claude)!.Previous!.Version, jobs.Of(Claude)));
        Assert.Null(toolchain.Entry(Codex));
    }

    sealed class Slow(TaskCompletionSource entered) : IToolInstaller
    {
        public Task<string> LatestAsync(string package, CancellationToken ct) => Task.FromResult("1.0.0");

        public async Task<string> InstallAsync(string package, string version, string folder, CancellationToken ct)
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return "";
        }
    }

    [Fact]
    public async Task A_cancel_stops_the_running_install_leaves_nothing_installed_and_is_not_a_failure_and_one_with_none_running_answers_false()
    {
        var entered = new TaskCompletionSource();
        var jobs = Jobs(new Slow(entered));
        Assert.False(await jobs.CancelAsync(Claude));
        var running = jobs.Start(Claude, update: false);
        await entered.Task.WaitAsync(Harness.Guard);

        Assert.True(await jobs.CancelAsync(Claude));
        await running.WaitAsync(Harness.Guard);

        Assert.Equal((null, null), (jobs.Of(Claude), jobs.VersionOf(Claude)));
    }

    [Fact]
    public async Task A_failed_install_says_so_in_words_not_in_the_installer_s_text_and_the_next_press_starts_afresh_while_two_at_once_are_one_job()
    {
        var log = new List<string>();
        var jobs = Jobs(log: line => { lock (log) log.Add(line); });   // no version of the package is published: the registry says so

        await jobs.Start(Claude, update: false).WaitAsync(Harness.Guard);

        var failed = jobs.Of(Claude)!;
        Assert.Equal((AccountWords.AdapterFailed, false, true), (failed.Failed!.Key, failed.Failed.Args?.Values.Any(v => v.Contains(dir.Path)) == true, log.Count > 0));
        registry.Version(Published.Claude, "1.0.0");
        var (first, second) = (jobs.Start(Claude, update: false), jobs.Start(Claude, update: false));
        Assert.Same(first, second);
        await first.WaitAsync(Harness.Guard);
        Assert.Equal(("1.0.0", null), (jobs.VersionOf(Claude), jobs.Of(Claude)));
        Assert.Throws<ArgumentException>(() => { _ = jobs.Start(AgentId.OpenAiCompatible, update: false); });   // a kind that ships as no package has nothing to install
    }
}
