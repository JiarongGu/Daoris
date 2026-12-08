using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

public class GitRunnerTests
{
    static GitRunner Runner(Scratch scratch, IReadOnlyDictionary<string, string?>? inherited = null) =>
        new(new HeldProcesses(scratch.Sub("held")), new Scheduler(new Kernel.Tests.TestMachine(), new FakeClock()),
            TimeSpan.FromSeconds(60), inherited);

    [Fact]
    public async Task A_call_ignores_a_inherited_repository_locator_and_sets_long_paths()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch.Sub("repo"));
        var elsewhere = new Scratch();
        try
        {
            var other = Repo.Seeded(elsewhere.Sub("repo"));
            var inherited = new Dictionary<string, string?>
            {
                ["PATH"] = Environment.GetEnvironmentVariable("PATH"),
                ["GIT_DIR"] = Path.Combine(other.Folder, ".git"),
                ["GIT_WORK_TREE"] = other.Folder,
            };
            var runner = Runner(scratch, inherited);
            Assert.DoesNotContain("GIT_DIR", runner.Environment().Keys);

            repo.Commit("a.txt", "one\n", "base");   // only this repository has a commit: HEAD resolves only where the locator was ignored
            var head = await runner.RunAsync(repo.Folder, ["rev-parse", "--verify", "HEAD"], CancellationToken.None);
            Assert.Equal(0, head.ExitCode);

            var longPaths = await runner.RunAsync(repo.Folder, ["config", "--get", "core.longpaths"], CancellationToken.None);
            Assert.Equal(0, longPaths.ExitCode);
        }
        finally { elsewhere.Dispose(); }
    }
}
