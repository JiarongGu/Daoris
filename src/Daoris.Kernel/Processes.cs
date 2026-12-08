using System.IO.Pipelines;

namespace Daoris.Kernel;

/// <summary>What to start. A null environment value removes the variable; with ClearInherited the environment is exactly the
/// non-null entries. A non-null Stdin is written and the input closed; null leaves the input open for the caller. A line it writes past MaxLine
/// characters, on either stream, ends that stream's read with an InvalidDataException.</summary>
public sealed record ProcessSpec(string Program, IReadOnlyList<string> Arguments, string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment, bool ClearInherited, string? Stdin)
{
    public int MaxLine { get; init; } = int.MaxValue;
}

/// <summary>The process port (design 52, D413): the one way the core and the programs start a process. The Host composes the real one (the system layer's
/// <c>HeldProcesses</c>); a test gives its own.</summary>
public interface IProcesses
{
    /// <summary>Starts the spec as <paramref name="owner"/>'s; it runs once this returns. Throws where it could not start: an IOException where the program is
    /// found nowhere, naming it.</summary>
    IProcess Start(ProcessSpec spec, string owner);

    /// <summary>The program of each process this port started that still runs, as its spec named it (a side that keeps records counts an earlier host's too).</summary>
    IReadOnlyList<string> LivePrograms();
}

/// <summary>A started process: its input as a pipe (written with <see cref="PipeText.WriteLineAsync"/>, which waits without a thread while the program does
/// not read), its output and its error stream each as the one line reader it keeps for its life (bounded by the spec's MaxLine; a later enumeration goes on
/// where the last stopped, so the bounded run reads on past a cut line), its exit, and the end of it with everything it started. Disposing it ends that tree.</summary>
public interface IProcess : IAsyncDisposable
{
    PipeWriter Input { get; }
    IAsyncEnumerable<string> Lines { get; }
    IAsyncEnumerable<string> ErrorLines { get; }
    /// <summary>Its exit code, once it ended.</summary>
    Task<int> Exited { get; }
    /// <summary>What it and everything it started have used so far, kept after it ended; null where the side measures none.</summary>
    ProcessUsage? Usage { get; }
    /// <summary>Ends it and everything it started, then waits for its exit.</summary>
    Task EndTreeAsync();
}

/// <summary>What is done with a process over the port, the same whichever side starts it.</summary>
public static class ProcessRuns
{
    // What the pumps get once the process ended, so a grandchild holding a pipe cannot hold the run.
    static readonly TimeSpan Drain = TimeSpan.FromSeconds(5);

    /// <summary>One bounded run, the one way a gate or a builder's script runs: each line of both streams handed to <paramref name="heard"/> as it comes (from two
    /// readers at once), a line past the spec's MaxLine said cut and its stream read on to its end, so a long line never stalls the writer; at the deadline its tree
    /// is ended. The exit code, or none where the deadline ended it; the caller's cancellation ends it too and is thrown.</summary>
    public static async Task<int?> RunAsync(this IProcesses processes, ProcessSpec spec, string owner, TimeSpan deadline, Action<string> heard, CancellationToken ct, AdmissionLease? lease = null)
    {
        await using var process = processes.Start(spec, owner);
        lease?.Watch(process);
        async Task Pump(IAsyncEnumerable<string> lines)
        {
            for (var read = true; read;)
                try { await foreach (var line in lines) heard(line); read = false; }
                catch (InvalidDataException) { heard($"[a line ran past {spec.MaxLine} characters; what was read of it is cut]"); }
                catch (Exception e) when (e is ObjectDisposedException or IOException or InvalidOperationException) { read = false; }
        }
        var pumping = Task.WhenAll(Pump(process.Lines), Pump(process.ErrorLines));
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bound.CancelAfter(deadline);
        try
        {
            var code = await process.Exited.WaitAsync(bound.Token);
            await Task.WhenAny(pumping, Task.Delay(Drain));
            return code;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await process.EndTreeAsync();
            await Task.WhenAny(pumping, Task.Delay(Drain));
            return null;
        }
    }
}
