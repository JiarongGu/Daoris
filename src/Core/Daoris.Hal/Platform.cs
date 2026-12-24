namespace Daoris.Hal;

/// <summary>The machine at startup, before a record or the Hal service is open.</summary>
public interface IPlatform
{
    IPaths Paths { get; }
    IFiles Files { get; }
    IProcesses Processes { get; }
    ILoad Load { get; }
    /// <summary>None where a platform reads no Git repository inside this process. One over another's files hands that one's on.</summary>
    IRepositories? Repositories => null;
    /// <summary>What a program the person starts themselves finds here, by the names that hold no secret, read anew each time: the search path, the folders
    /// for what is theirs and for what is temporary, where their tools are (<see cref="ToolVariables"/>), and how to reach the network.</summary>
    IReadOnlyDictionary<string, string> ProgramEnvironment { get; }

    /// <summary>The first thing an entry does with its arguments. A system can need this same program started again for a moment
    /// of its own work (Windows sends an ask from one): then this was that moment, and the entry returns the code given.
    /// Otherwise none: the entry goes on, and the platform may start it so from now on.</summary>
    int? Enter(IReadOnlyList<string> arguments);

    /// <summary>The supplied home, or this system's home for the current person.</summary>
    FilePath ResolveHome(string? folder);
}
