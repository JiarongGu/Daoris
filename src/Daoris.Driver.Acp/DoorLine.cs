using System.Collections.Immutable;
using System.IO.Pipes;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>How the child that an ACP program starts for the doors reaches them. The child only passes lines on, so what it is depends on the system the
/// program runs on and on nothing else.</summary>
abstract class DoorLine : IDisposable
{
    /// <summary>What the program is told to start.</summary>
    public abstract (string Command, string[] Arguments) Child { get; }

    /// <summary>The variables that start needs over the program's own.</summary>
    public virtual IReadOnlyDictionary<string, string> Variables => ImmutableDictionary<string, string>.Empty;

    /// <summary>What the child says and what it is told, once it can be there.</summary>
    public abstract Task<(Stream Says, Stream Told)> OpenAsync(CancellationToken stop);

    /// <summary>Why the line ended by itself, where something of it can say.</summary>
    public virtual Task<string> WhyAsync(CancellationToken stop) => Task.FromResult("");
    public abstract void Dispose();
}

/// <summary>On the system Daoris runs on the child is the running program itself, and a named pipe leads from it (<see cref="AcpTools"/>).</summary>
sealed class PipeLine : DoorLine
{
    readonly NamedPipeServerStream pipe;

    public PipeLine()
    {
        var name = $"daoris-{Guid.NewGuid():N}";
        (var command, var arguments, Variables) = AcpTools.Child(name);
        Child = (command, arguments);
        pipe = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
    }

    public override (string, string[]) Child { get; }
    public override IReadOnlyDictionary<string, string> Variables { get; }

    public override async Task<(Stream, Stream)> OpenAsync(CancellationToken stop)
    {
        await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
        return (pipe, pipe);
    }

    public override void Dispose() => pipe.Dispose();
}

/// <summary>At a site neither that pipe nor a program of Daoris's is there. The child is a shell of the site, and Daoris starts another one beside the
/// program, as the run starts everything. The two meet at a pair of named pipes in a folder of their own, which is gone once they have met. Nothing is
/// installed there, no port is opened, and it does not matter whether the site can reach this system or lets a program of it be started.</summary>
/// <param name="answered">The program has said something. One that is not installed there never does, and the run then ends with that program's own start
/// as its last, which is the one its end is told by.</param>
sealed class SiteLine(IMachine machine, ProgramEnvironment site, string folder, Task answered) : DoorLine
{
    const string Shell = "/bin/sh";

    // Either end can arrive first. Opening a FIFO waits for its peer without a timer or a helper.
    const string Meeting = """
        d=$1
        umask 077
        if [ ! -p "$d/up" ]; then
          mkdir -p "$d" || exit 1
          mkfifo "$d/down" "$d/up" 2>/dev/null || { [ -p "$d/down" ] && [ -p "$d/up" ]; } || exit 1
        fi

        """;

    // Open down both ways so the first write can precede the child. Close when either end goes away.
    static readonly string Held = (Meeting + """
        trap 'rm -rf "$d"; kill $a $b 2>/dev/null' EXIT
        trap 'exit 0' HUP INT TERM
        exec 3<&0 4<>"$d/down"
        (cat <&3 >&4; kill $$) & a=$!
        cat "$d/up" 3<&- 4>&- & b=$!
        exec <&- 3<&- 4>&-
        wait $b
        """).ReplaceLineEndings("\n");

    // Neither half may keep the other's end open, or nobody learns that it is gone.
    static readonly string Passes = (Meeting + """
        exec 3<"$d/down" 4>"$d/up" || exit 1
        rm -rf "$d"
        cat <&3 4>&- &
        exec cat >&4 3<&-
        """).ReplaceLineEndings("\n");

    readonly string meet = $"/tmp/daoris-{Guid.NewGuid():N}";
    ProgramStreams? held;

    public override (string, string[]) Child => (Shell, ["-c", Passes, "daoris", meet]);

    public override async Task<(Stream, Stream)> OpenAsync(CancellationToken stop)
    {
        await answered.WaitAsync(stop).ConfigureAwait(false);
        var started = await machine.StartAsync(Shell, ["-c", Held, "daoris", meet], folder, site.Start(), ProgramGrace.AtInputsEnd, stop).ConfigureAwait(false);
        held = started.Required().Streams ?? throw new IOException("the shell has no streams");
        return (held.Output, held.Input);
    }

    public override async Task<string> WhyAsync(CancellationToken stop)
    {
        using var error = new StreamReader(held!.Error, leaveOpen: true);
        return (await error.ReadToEndAsync(stop).ConfigureAwait(false)).Trim();
    }

    public override void Dispose() => held?.Dispose();
}
