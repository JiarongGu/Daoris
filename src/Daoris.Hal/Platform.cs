namespace Daoris.Hal;

/// <summary>The machine at startup, before a record or the Hal service is open.</summary>
public interface IPlatform
{
    IPaths Paths { get; }
    IFiles Files { get; }
    IProcesses Processes { get; }
    ILoad Load { get; }
    IReadOnlyDictionary<string, string> ProgramEnvironment { get; }

    /// <summary>The supplied home, or this system's home for the current person.</summary>
    FilePath ResolveHome(string? folder);
    string FolderKey(FilePath folder);
    IDisposable Hold(FilePath file);
}
