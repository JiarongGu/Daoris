using Daoris.Hal;
using Daoris.Hal.Protocol;
using Xunit;

namespace Daoris.Testing;

internal sealed class GitFixture(IProcesses system, CancellationToken ct, params string[] options)
{
    readonly Dictionary<string, string> environment = new(system.RequiredEnvironment)
        { ["PATH"] = Environment.GetEnvironmentVariable("PATH")! };
    // Git runs here without the profile, so no person's global configuration reaches the tests.
    internal ProgramEnvironment Handed => new(new Dictionary<string, string> { ["PATH"] = environment["PATH"] });

    internal async Task InitAsync(FilePath repo)
    {
        await Run(repo, "init", "-b", "main");
        await Run(repo, "config", "user.name", "Test");
        await Run(repo, "config", "user.email", "test@example.invalid");
    }

    internal async Task<string> Run(FilePath cwd, params string[] args)
    {
        var started = system.Start(new("git", [.. options, .. args], environment, cwd));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        tree.Input.Close();
        var output = new StreamReader(tree.Output).ReadToEndAsync(ct);
        var error = new StreamReader(tree.Error).ReadToEndAsync(ct);
        Assert.True((await tree.Exited.WaitAsync(ct)).Code == 0, await error);
        return (await output).TrimEnd('\r', '\n');
    }
}
