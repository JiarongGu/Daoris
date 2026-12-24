using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A whole system in memory, for a host and all it opens to run on: its files, its programs, its load, and how it names folders
/// (<see cref="MemoryPaths"/>) and variables (<see cref="FakeProcesses.VariableNames"/>). None of it is the real system's.</summary>
public sealed class MemoryPlatform(IFiles files, FakeProcesses processes, IPaths? paths = null) : IPlatform
{
    public IPaths Paths { get; } = paths ?? new MemoryPaths();
    public IFiles Files => files;
    public IProcesses Processes => processes;
    public ILoad Load { get; init; } = new FakeLoad(processes.Clock);
    public IReadOnlyDictionary<string, string> ProgramEnvironment { get; } =
        new Dictionary<string, string> { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" };

    public int? Enter(IReadOnlyList<string> arguments) => null;

    public FilePath ResolveHome(string? folder) => folder is null ? FilePath.Parse("/portable/state") : Paths.FromSystem(folder);
}
