namespace Daoris.Hal;

/// <summary>What to start: a program, a bare name found on the environment's PATH (never in the working folder) or a path
/// in the system's own spelling (relative to the working folder), its arguments one by one, exactly the environment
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
/// a name that is empty or holds `=`, or what else a system cannot hold). AtCap: its group, or one around it, holds as
/// many processes as its cap allows (a system may say so too for a quota of its own spent elsewhere).</summary>
public enum StartFailure { NotFound, NotRunnable, Denied, NoWorkingFolder, Unrepresentable, GroupEnded, AtCap, System }

/// <summary>A start: the program running as a tree, or why it never started (a value, with nothing left behind).</summary>
public abstract record StartResult
{
    StartResult() { }

    public sealed record Started(ITree Tree) : StartResult;

    public sealed record NotStarted(StartFailure Why, string Detail) : StartResult;
}

public enum ExitKind { Finished, Stopped, Killed }

/// <summary>How a program ended: on its own, with its code; stopped, after an ask went out and with no kill, with its
/// code (after, not by it: a program that finished as the ask came is told stopped too); or killed. A code is the
/// system's: a program the ask ended has the code its system gives, which differs between systems.</summary>
public sealed record Exit(ExitKind Kind, int Code);

/// <summary>The system's part of a group, which <see cref="Group"/> stands on: where its programs start (each in every place
/// around it as well), a place inside it, and what every program in it and in its places has used. Each system gives its
/// own (a job on Windows), the stand-in its own. Disposal after sealing is retryable even if the place closed.</summary>
public interface IGroupPlace : IDisposable
{
    StartResult Start(StartSpec spec);

    IGroupPlace Open();

    Usage Measure();

    /// <summary>Terminate the entire place. Only a place with no descendants beyond its trees can use the default.</summary>
    void Terminate(IReadOnlyList<ITree> roots) => Group.KillTrees(roots);

    /// <summary>Pass the joins queued before the count fell to zero.</summary>
    Task FlushAsync() => Task.CompletedTask;

    /// <summary>At zero, verify the last exits and detach the watcher in one step. False while an exit is pending.</summary>
    bool TrySeal() => true;

    /// <summary>As <see cref="IGroup.Cap"/>, the caps already found valid.</summary>
    Caps Cap(Caps caps);

    event Action<CapReached>? Reached;
}

/// <summary>Where programs start: the machine's own place, or a group.</summary>
public interface IProcesses
{
    StartResult Start(StartSpec spec);

    /// <summary>What the system needs in a program's environment; never added to a start.</summary>
    IReadOnlyDictionary<string, string> RequiredEnvironment { get; }

    /// <summary>How the system tells two variables of an environment apart: Windows takes `Path` and `PATH` for one, a case-sensitive
    /// system for two. The environment's own rule, never assumed to be the file names' (<see cref="IPaths.FolderComparer"/>).</summary>
    StringComparison VariableNames { get; }

    /// <summary>A group in this place: what starts in it, and in its own groups, shares its fate.</summary>
    IGroup OpenGroup();
}

/// <summary>Programs that share a fate, a group inside it sharing its fate as well. Asking it to stop asks every program
/// started in it and in its groups, as <see cref="ITree.RequestStop"/> asks one. Killing the group ends every program
/// started in it and in its groups, as killed, and nothing else; the group starts on at once. Disposal kills and waits
/// for the whole group to drain. A failed disposal can be retried. From the first disposal on, a start here or inside is refused as
/// <see cref="StartFailure.GroupEnded"/>. As every program, none outlives the process that started it; what a program
/// has a service of the system run for it is no part of its tree, nor of its group. <see cref="Group"/> is every
/// implementation's.</summary>
public interface IGroup : IProcesses, IAsyncDisposable
{
    /// <summary>End within the same bound as the work around it.</summary>
    Task EndAsync(GroupDeadline deadline) => deadline.WaitAsync(DisposeAsync().AsTask());

    void RequestStop();

    void Kill();

    /// <summary>What every program in it and in its groups has used, read now, those that ended included; once it has ended,
    /// what they had used at its end.</summary>
    Usage Measure();

    /// <summary>Holds every program in it and in its groups to these caps from now on, in place of those before, and arms the
    /// telling of each cap set to a value it did not have (so a layer above that slows a group, its notice as it was, is not
    /// told again); returns them as this system holds them: memory and processes as given (each group around holds its own
    /// besides), a processor share as the processors' worth it is held to, at the system's grain, at least its grain, and no
    /// more than the groups around give, or none where the system cannot hold one. A cap at or below zero is refused
    /// (<see cref="ArgumentOutOfRangeException"/>), as are caps on a group that ended (<see cref="ObjectDisposedException"/>).</summary>
    Caps Cap(Caps caps);

    /// <summary>Told when a cap is reached, each kind once until it is set anew (<see cref="CapReached.Tell"/>): its memory past
    /// the notice (a notice set anew below what the group holds tells at once or at its next allocation); a start
    /// refused at the process cap (a start of Daoris's is refused as <see cref="StartFailure.AtCap"/> besides;
    /// a system may not promise its notice of it).</summary>
    event Action<CapReached>? Reached;
}

/// <summary>A started program and everything it starts. Its streams are bytes, written and read as they come: a program
/// whose output nobody reads waits once the system's pipe is full, so a caller reads both outputs or drops them; what it
/// wrote before its end stays to be read after it; writing to it once it ended is refused. The tree ends with its root:
/// when the program ends, whatever it left running is ended too, and its output ends.</summary>
public interface ITree : IAsyncDisposable
{
    /// <summary>The program's process id, for the record and the window.</summary>
    int Id { get; }

    Stream Input { get; }

    Stream Output { get; }

    Stream Error { get; }

    /// <summary>The program's own end, with its code; what it started is ended with it as it ends, the end not waiting on them.</summary>
    Task<Exit> Exited { get; }

    /// <summary>What the whole tree has used, read now, what ended in it included; once it is disposed, what it had used then.
    /// At its end what it started is being ended, so a reading then may still count a descendant and its memory; once it
    /// ended, its memory is what the system still keeps for its ended programs. Where that last reading failed, an
    /// <see cref="InvalidOperationException"/>.</summary>
    Usage Measure();

    /// <summary>Ends the whole tree at once; after the program's own end it changes nothing. Disposing does the same for a tree
    /// still running, then releases it; disposing again, or killing after, changes nothing.</summary>
    void Kill();

    /// <summary>Sends the system's polite signal to the tree once, which the programs able to take it may take to end
    /// cleanly, and returns; it never throws. The input stays open (the caller ends it by disposing
    /// <see cref="Input"/>), and how long to wait before <see cref="Kill"/> is the caller's. After the end or a kill,
    /// asked again, or where no ask can go out, it changes nothing.</summary>
    void RequestStop();
}
