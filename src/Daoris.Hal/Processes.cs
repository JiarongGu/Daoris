namespace Daoris.Hal;

/// <summary>What to start: a program, found as the system finds it (a bare name on the environment's PATH, never in the
/// working folder) or by its path (relative to the working folder), its arguments one by one, exactly the environment
/// given (a caller that wants the host's copies it), and the folder it runs in.</summary>
public sealed record StartSpec(string Program, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, FilePath WorkingFolder)
{
    /// <summary>What no system can carry as given, or none: a NUL in the program, an argument, a variable's name or value,
    /// and a variable's name that is empty or holds `=` (every system splits a variable at its first `=`).</summary>
    public string? Unrepresentable()
    {
        if (Program.Contains('\0')) return "the program's name holds a NUL";
        if (Arguments.FirstOrDefault(a => a.Contains('\0')) is { } argument) return $"an argument holds a NUL ({argument.Length} characters)";
        foreach (var (name, value) in Environment)
        {
            if (name.Length == 0 || name.Contains('=') || name.Contains('\0')) return $"the variable name '{name.Replace("\0", "\\0")}' cannot be carried";
            if (value.Contains('\0')) return $"the variable {name} holds a NUL";
        }
        return null;
    }
}

/// <summary>Why a program never started. Unrepresentable: an argument or variable the system cannot carry as given (a NUL,
/// a name that is empty or holds `=`; on a system, what else it cannot hold, such as a command line past its limit).
/// AtCap: its group, or one around it, holds as many processes as its cap allows (on Windows, under such a cap, or another
/// of the system's quotas is spent).</summary>
public enum StartFailure { NotFound, NotRunnable, Denied, NoWorkingFolder, Unrepresentable, GroupEnded, AtCap, System }

/// <summary>A start: the program running as a tree, or why it never started (a value, with nothing left behind).</summary>
public abstract record StartResult
{
    StartResult() { }

    public sealed record Started(ITree Tree) : StartResult;

    public sealed record NotStarted(StartFailure Why, string Detail) : StartResult;
}

public enum ExitKind { Finished, Stopped, Killed }

/// <summary>How a program ended: on its own, with its code; stopped, after it was asked to stop and before any kill, with
/// its code (a program that ended as the ask came is told stopped too); or killed (the code is the system's).</summary>
public sealed record Exit(ExitKind Kind, int Code);

/// <summary>The system's part of a group, which <see cref="Group"/> stands on: where its programs start (each in every place
/// around it as well), a place inside it, and what every program in it and in its places has used. Each system gives its
/// own (a job on Windows), the stand-in its own; it is never ended, and is released once its group has ended.</summary>
public interface IGroupPlace : IDisposable
{
    StartResult Start(StartSpec spec);

    IGroupPlace Open();

    Usage Measure();

    /// <summary>As <see cref="IGroup.Cap"/>, the caps already found valid.</summary>
    Caps Cap(Caps caps);

    event Action<CapReached>? Reached;
}

/// <summary>Where programs start: the machine's own place, or a group.</summary>
public interface IProcesses
{
    StartResult Start(StartSpec spec);

    /// <summary>The file a start of this program with this environment and working folder would run, found as the start finds
    /// it (the start and this share one search); none where none is found, where a start is refused as
    /// <see cref="StartFailure.NotFound"/>. A group answers as the processes it was opened from.</summary>
    FilePath? Find(string program, IReadOnlyDictionary<string, string> environment, FilePath workingFolder);

    /// <summary>What the system needs in every program's environment, with the values this process has (on Windows
    /// `SystemRoot`, without which a program cannot reach the network): offered to the layer that builds an environment, never
    /// added to a start. A group answers as the processes it was opened from.</summary>
    IReadOnlyDictionary<string, string> RequiredEnvironment { get; }

    /// <summary>A group in this place: what starts in it, and in its own groups, shares its fate.</summary>
    IGroup OpenGroup();
}

/// <summary>Programs that share a fate, a group inside it sharing its fate as well. Killing the group ends every program
/// started in it and in its groups, as killed, and nothing else; the group starts on at once. Disposing it ends what runs
/// in it and waits for each program's own end; a start after, in it or in a group inside it, is refused as
/// <see cref="StartFailure.GroupEnded"/>. As every program, none outlives the process that started it; what a program
/// has a service of the system run for it is no part of its tree, nor of its group. <see cref="Group"/> is every
/// implementation's.</summary>
public interface IGroup : IProcesses, IAsyncDisposable
{
    void Kill();

    /// <summary>What every program in it and in its groups has used, read now, those that ended included; once it has ended,
    /// what they had used at its end, or, where that reading failed, an <see cref="InvalidOperationException"/>.</summary>
    Usage Measure();

    /// <summary>Holds every program in it and in its groups to these caps from now on, in place of those before, and arms the
    /// telling of each cap set to a value it did not have (so a layer above that slows a group, its notice as it was, is not
    /// told again); returns them as this system holds them: memory and processes as given (each group around holds its own
    /// besides), a processor share as the processors' worth it is held to, at the system's grain, at least its grain, and no
    /// more than the groups around give, or none where the system cannot hold one. A cap at or below zero is refused
    /// (<see cref="ArgumentOutOfRangeException"/>), as are caps on a group that ended (<see cref="ObjectDisposedException"/>).</summary>
    Caps Cap(Caps caps);

    /// <summary>Told when a cap is reached, each kind once until it is set anew (<see cref="CapReached.Tell"/>): its memory past
    /// the notice (a notice set anew below what the group holds tells at once or at its next allocation); an allocation
    /// refused at the ceiling; a start refused at the process cap (a start of Daoris's is refused as
    /// <see cref="StartFailure.AtCap"/> besides). Windows does not promise its notices of the last two.</summary>
    event Action<CapReached>? Reached;

    /// <summary>Stops every program in it and in its groups together, each as <see cref="ITree.StopAsync"/> does, under one
    /// grace; the group starts on at once.</summary>
    Task StopAsync(TimeSpan grace);
}

/// <summary>A started program and everything it starts. Its streams are bytes, written and read as they come: a program
/// whose output nobody reads waits once the system's pipe is full, so a caller reads both outputs or drops them; what it
/// wrote before its end stays to be read after it; writing to it once it ended is refused. The tree ends with its root:
/// when the program ends, whatever it left running is ended too, and its output ends.</summary>
public interface ITree : IAsyncDisposable
{
    /// <summary>The program's process id, for the record and the owner's eye.</summary>
    int Id { get; }

    Stream Input { get; }

    Stream Output { get; }

    Stream Error { get; }

    /// <summary>The program's own end, with its code; what it started is ended with it as it ends, the end not waiting on them.</summary>
    Task<Exit> Exited { get; }

    /// <summary>What the whole tree has used, read now, what ended in it included; once it is disposed, what it had used then.
    /// At its end what it started is being ended, so a reading then may still count a descendant and its memory. Once it ended, its memory is what the system still keeps for its ended programs: on Windows a remainder of each (up
    /// to about a MiB, more under load), held while the output it wrote is open to read and let go by the system soon after the tree is
    /// disposed.</summary>
    Usage Measure();

    /// <summary>Ends the whole tree at once; after the program's own end it changes nothing. Disposing does the same for a tree
    /// still running, then releases it; disposing again, or killing after, changes nothing.</summary>
    void Kill();

    /// <summary>Asks the tree to stop, by the next polite step not yet taken, and returns at once: first its input ends,
    /// and a write left waiting on it or made after is refused; asked again, the system's polite signal, which the
    /// programs of the tree able to take it may take to end cleanly. The signal is a courtesy, sent only where it reaches
    /// nothing outside the tree: one that cannot be sent changes nothing else. After the end it changes nothing.</summary>
    void RequestStop();

    /// <summary>Stops the tree within the grace, as <see cref="Stopping"/> does: the input ends; a while after, the polite
    /// signal if it still runs; at the grace, the kill. No grace kills at once. A stop under way is joined, its grace
    /// standing.</summary>
    Task<Exit> StopAsync(TimeSpan grace);
}
