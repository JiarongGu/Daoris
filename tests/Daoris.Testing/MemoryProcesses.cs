using System.Buffers;
using System.IO.Pipelines;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Testing;

/// <summary>A program's logic: what it does with what it runs with, and its exit code.</summary>
public delegate int ProgramLogic(ProgramIo io);

/// <summary>What a program runs with: its arguments, its streams as bytes and as UTF-8 text, its environment and folder, its id; how it starts itself again (a
/// child in its tree), ends itself with a code, and waits. The stub agent's executable gives its own process's; an in-memory process its pipes' and its spec's.
/// Once an in-memory process is ended, its next read, write or wait throws, as a killed process runs no further.</summary>
public sealed class ProgramIo
{
    public required IReadOnlyList<string> Arguments { get; init; }
    public required Stream Input { get; init; }
    public required Stream Output { get; init; }
    public required TextReader In { get; init; }
    public required TextWriter Out { get; init; }
    public required TextWriter Error { get; init; }
    public required IReadOnlyDictionary<string, string> Environment { get; init; }
    public required string Folder { get; init; }
    public required int Id { get; init; }
    /// <summary>Starts this program again with the arguments, in this one's tree (ended with it); its id.</summary>
    public required Func<IReadOnlyList<string>, int> Again { get; init; }
    /// <summary>Ends the program at once with the code, from any of its threads; nothing after it runs on the thread that called it.</summary>
    public required Action<int> Exit { get; init; }
    /// <summary>Cancelled once the program is ended from outside; never, for a process of its own.</summary>
    public CancellationToken Ended { get; init; }

    public string? Variable(string name) => Environment.TryGetValue(name, out var value) ? value : null;

    /// <summary>Waits the milliseconds given (forever for -1), or throws once the program is ended.</summary>
    public void Pause(int ms)
    {
        if (!Ended.CanBeCanceled) Thread.Sleep(ms);
        else if (Ended.WaitHandle.WaitOne(ms)) throw new OperationCanceledException(Ended);
    }
}

/// <summary>The process port's fake side (design 52, D413): it runs a program's logic in this process instead of starting one, the program's streams a
/// <see cref="Pipe"/> each way. The program a spec names is looked up in the table given (one found nowhere is refused as the real side refuses it); its logic
/// runs on a thread of its own with the spec's environment (the inherited one unless cleared) and folder. What it starts again is in its tree, which ending the
/// process ends and its own exit ends, as a job does; it measures no usage. <see cref="Crash"/> ends every process where it stands, as a host's death ends its
/// jobs.</summary>
public sealed class MemoryProcesses(Func<ProcessSpec, ProgramLogic?> programs) : IProcesses
{
    static int ids = 100_000;
    readonly List<MemoryProcess> started = [];

    public IProcess Start(ProcessSpec spec, string owner) => Begin(spec, null);

    MemoryProcess Begin(ProcessSpec spec, MemoryProcess? parent)
    {
        var logic = programs(spec) ?? throw new FileNotFoundException($"'{spec.Program}' is not a program this host runs", spec.Program);
        var process = new MemoryProcess(spec, Interlocked.Increment(ref ids), parent);
        lock (started) started.Add(process);
        process.Run(logic, arguments => Begin(spec with { Arguments = arguments, Stdin = null }, process).Id);
        return process;
    }

    /// <summary>The program of each process started here (not again by a program) that still runs.</summary>
    public IReadOnlyList<string> LivePrograms()
    {
        lock (started) return [.. started.Where(p => p.Parent is null && !p.Exited.IsCompleted).Select(p => p.Spec.Program)];
    }

    /// <summary>The exit of the process with the id, a program's child among them; one this host never ran has none to wait for.</summary>
    public Task<int> ExitOf(int id)
    {
        lock (started) return started.FirstOrDefault(p => p.Id == id)?.Exited ?? Task.FromException<int>(new ArgumentException($"no process {id} ran here"));
    }

    /// <summary>The host dies: every process ends where it stands.</summary>
    public void Crash()
    {
        List<MemoryProcess> all;
        lock (started) all = [.. started];
        foreach (var process in all) process.End(1);
    }
}

/// <summary>One in-memory process: its input pipe (written by the caller, read by the program), its output and error pipes (the other way), its exit, and the
/// processes its program started again, which end with it.</summary>
sealed class MemoryProcess : IProcess
{
    static readonly UTF8Encoding Utf8 = new(false);

    // Each pipe pauses its writer at its default 64 KiB, as the real side's input does. The program's side blocks on its own thread, so what wakes it runs
    // inline; the caller's side is awaited, so what wakes it runs on the pool, never on the program's thread.
    readonly Pipe input = new(new PipeOptions(readerScheduler: PipeScheduler.Inline, useSynchronizationContext: false)),
        output = new(new PipeOptions(writerScheduler: PipeScheduler.Inline, useSynchronizationContext: false)),
        error = new(new PipeOptions(writerScheduler: PipeScheduler.Inline, useSynchronizationContext: false));
    readonly Ending outputEnd, errorEnd;
    readonly CancellationTokenSource ended = new();
    readonly TaskCompletionSource<int> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<MemoryProcess> children = [];
    int ending;

    public MemoryProcess(ProcessSpec spec, int id, MemoryProcess? parent)
    {
        (Spec, Id, Parent) = (spec, id, parent);
        (outputEnd, errorEnd) = (new Ending(output.Writer), new Ending(error.Writer));
        Lines = new LineReader(output.Reader, spec.MaxLine);
        ErrorLines = new LineReader(error.Reader, spec.MaxLine);
        if (parent is not null) lock (parent.children) parent.children.Add(this);
        if (spec.Stdin is null) return;
        input.Writer.Write(Utf8.GetBytes(spec.Stdin));
        input.Writer.Complete();
    }

    public ProcessSpec Spec { get; }
    public int Id { get; }
    public MemoryProcess? Parent { get; }
    public PipeWriter Input => input.Writer;
    public IAsyncEnumerable<string> Lines { get; }
    public IAsyncEnumerable<string> ErrorLines { get; }
    public Task<int> Exited => exited.Task;
    public ProcessUsage? Usage => null;

    public void Run(ProgramLogic logic, Func<IReadOnlyList<string>, int> again)
    {
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Spec.ClearInherited)
            foreach (System.Collections.DictionaryEntry e in System.Environment.GetEnvironmentVariables()) environment[(string)e.Key] = (string?)e.Value ?? "";
        foreach (var (name, value) in Spec.Environment)
            if (value is null) environment.Remove(name);
            else environment[name] = value;
        var stdin = input.Reader.AsStream(leaveOpen: true);
        var io = new ProgramIo
        {
            Arguments = Spec.Arguments, Input = stdin, Output = outputEnd, In = new StreamReader(stdin, Utf8), Out = Text(outputEnd), Error = Text(errorEnd),
            Environment = environment, Folder = Spec.WorkingDirectory, Id = Id, Again = again, Ended = ended.Token,
            Exit = code => { End(code); throw new OperationCanceledException(ended.Token); },
        };
        new Thread(() =>
        {
            var code = unchecked((int)0xE0434352);   // what a .NET program that threw exits with
            try { code = logic(io); }
            catch (Exception e) when (ended.IsCancellationRequested && e is OperationCanceledException or IOException or ObjectDisposedException) { }
            catch (Exception e)
            {
                try { io.Error.WriteLine($"Unhandled exception. {e.GetType().FullName}: {e.Message}"); } catch (IOException) { }
            }
            End(code);
            input.Reader.Complete();   // a write after the exit is told the input no longer reads
        }) { IsBackground = true, Name = "in-memory " + Path.GetFileName(Spec.Program) }.Start();
    }

    static TextWriter Text(Stream stream) => TextWriter.Synchronized(new StreamWriter(stream, Utf8) { AutoFlush = true });

    /// <summary>Ends it and what it started with the code, once: its streams end after what was written, its exit is known, and its program's next read, write
    /// or wait throws.</summary>
    public void End(int code)
    {
        if (Interlocked.Exchange(ref ending, 1) == 1) return;
        ended.Cancel();
        try { input.Reader.CancelPendingRead(); } catch (InvalidOperationException) { }   // its program's read lets go, unless the program is done reading
        outputEnd.Shut();
        errorEnd.Shut();
        List<MemoryProcess> started;
        lock (children) started = [.. children];
        foreach (var child in started) child.End(1);
        exited.TrySetResult(code);   // last, as the real side's end is known once its job is closed: what it started has ended by then
    }

    public Task EndTreeAsync()
    {
        End(1);
        return exited.Task;
    }

    public ValueTask DisposeAsync() => new(EndTreeAsync());

    /// <summary>A pipe's writing end as a stream: each write flushed at once (waiting while the reader is a pipe's worth behind), and shut from either side; a
    /// write after it is shut is an IOException, as a write to a pipe whose reader is gone.</summary>
    sealed class Ending(PipeWriter writer) : Stream
    {
        readonly object gate = new();
        volatile bool shut;

        public override void Write(ReadOnlySpan<byte> bytes)
        {
            lock (gate)
            {
                if (shut) throw new IOException("the pipe is closed");
                writer.Write(bytes);
                if (writer.FlushAsync().AsTask().GetAwaiter().GetResult() is { IsCanceled: true } or { IsCompleted: true }) throw new IOException("the pipe is closed");
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public void Shut()
        {
            shut = true;
            writer.CancelPendingFlush();   // a write waiting on a reader that no longer reads lets go of the gate
            lock (gate) writer.Complete();
        }

        public override void Flush() { }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !shut;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
