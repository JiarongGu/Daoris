namespace Daoris.Hal;

/// <summary>What to start: a program, found as the system finds it (a bare name on the environment's PATH, never in the
/// working folder) or by its path (relative to the working folder), its arguments one by one, exactly the environment
/// given (a caller that wants the host's copies it), and the folder it runs in.</summary>
public sealed record StartSpec(string Program, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, FilePath WorkingFolder);

public enum StartFailure { NotFound, NotRunnable, Denied, NoWorkingFolder, System }

/// <summary>A start: the program running as a tree, or why it never started (a value, with nothing left behind).</summary>
public abstract record StartResult
{
    StartResult() { }

    public sealed record Started(ITree Tree) : StartResult;

    public sealed record NotStarted(StartFailure Why, string Detail) : StartResult;
}

public enum ExitKind { Finished, Killed }

/// <summary>How a program ended: on its own with its code, or killed (the code is the system's).</summary>
public sealed record Exit(ExitKind Kind, int Code);

/// <summary>Starts programs.</summary>
public interface IProcesses
{
    StartResult Start(StartSpec spec);
}

/// <summary>A started program and everything it starts. Its streams are bytes, written and read as they come: a program
/// whose output nobody reads waits once the system's pipe is full, so a caller reads both outputs or drops them. The tree
/// ends with its root: when the program ends, whatever it left running is ended too, and its output ends.</summary>
public interface ITree : IAsyncDisposable
{
    /// <summary>The program's process id, for the record and the owner's eye.</summary>
    int Id { get; }

    Stream Input { get; }

    Stream Output { get; }

    Stream Error { get; }

    /// <summary>Its end, once it ended and its tree is ended with it.</summary>
    Task<Exit> Exited { get; }

    /// <summary>Ends the whole tree at once. Disposing does the same for a tree still running, then releases it.</summary>
    void Kill();
}
