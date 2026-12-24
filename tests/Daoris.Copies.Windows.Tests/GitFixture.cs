using Daoris.Hal;
using Daoris.Hal.Protocol;
using Xunit;

namespace Daoris.Testing;

/// <summary>The system's processes, each started with variables of the test's own beside what its starter gives it.</summary>
internal sealed class Told(IProcesses system, params (string Name, string Value)[] variables) : IProcesses
{
    public IReadOnlyDictionary<string, string> RequiredEnvironment => system.RequiredEnvironment;
    public StringComparison VariableNames => system.VariableNames;
    public IGroup OpenGroup() => system.OpenGroup();
    public StartResult Start(StartSpec spec)
    {
        var given = new Dictionary<string, string>(spec.Environment);
        foreach (var (name, value) in variables) given[name] = value;
        return system.Start(spec with { Environment = given });
    }

    /// <summary>A person whose own Git writes CRLF, as Git for Windows sets itself up.</summary>
    internal static Told WritesCrlf(IProcesses system, string folder)
    {
        var file = Path.Combine(folder, "person.gitconfig");
        File.WriteAllText(file, "[core]\n\tautocrlf = true\n");
        return new(system, ("GIT_CONFIG_GLOBAL", file));
    }
}

internal sealed class GitFixture(IProcesses system, CancellationToken ct, params string[] options)
{
    readonly Dictionary<string, string> environment = new(system.RequiredEnvironment)
        { ["PATH"] = Environment.GetEnvironmentVariable("PATH")! };
    /// <summary>What the person has, as Hal reads it for a start.</summary>
    internal IReadOnlyDictionary<string, string> Person() => new Dictionary<string, string> { ["PATH"] = environment["PATH"] };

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
