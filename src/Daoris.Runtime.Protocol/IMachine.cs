using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>The calls a driver makes through Hal as the session. A replay supplies the same calls without a process.</summary>
public interface IMachine
{
    Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct);

    /// <summary>Whole files directly in this folder matching the suffix. An absent folder is empty.
    /// A failed listing or a missing listed file fails the reading.</summary>
    Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct);

    /// <summary>What this folder directly holds, by name. An absent folder is empty.</summary>
    Task<IReadOnlyList<(string Name, bool Folder)>> ListAsync(string folder, CancellationToken ct);

    /// <summary>One whole file, none where there is none.</summary>
    Task<byte[]?> ReadFileAsync(string path, CancellationToken ct);

    /// <summary>Hal's required variables and the system's rule for their names, which a launch is built over. Where the run's account lives at a
    /// site they are that site's, and every path to and from this machine is in its spelling.</summary>
    Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct);

    /// <summary>Start in a fresh group registered to this run. Closing bars further starts. Whoever ends the program, it is given
    /// its grace first.</summary>
    Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, ProgramGrace grace, CancellationToken ct);

    /// <summary>The exit code Hal tells the starter for this tree.</summary>
    Task<int> EndedAsync(string tree, CancellationToken ct);

    /// <summary>End the program and return once nothing of it runs. Its streams stay the caller's to read to their end.</summary>
    Task EndAsync(string tree, CancellationToken ct);
}
