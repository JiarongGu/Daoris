using System.IO.Pipelines;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A program of the stand-in: it reads and writes its streams and returns its code, and ends when it is killed.</summary>
public delegate Task<int> FakeProgram(ProgramIo io, CancellationToken killed);

/// <summary>The processes contract in memory, for the layers above to test on with no real process: a program is a name
/// registered with its logic, run on the pool over in-memory pipes; a working folder must be a folder of the files given.
/// What a program commits and the processor time it says it used are counted by its group. Held to the system's rules by
/// <see cref="ProcessesChecks"/>. A program started at a site is the same one, told where it is (<see cref="ProgramIo.Site"/>), and its group says that
/// its reading is not all there was.</summary>
public sealed class FakeProcesses(MemoryFiles files) : IProcesses
{
    readonly Dictionary<string, FakeProgram> programs = [];
    readonly object accounting = new();   // every meter's counts, changed one step at a time
    readonly Meter all = new();
    int lastId = 1000;

    public int Alive
    {
        get { lock (accounting) return all.Reading().Processes; }
    }

    public void Register(string name, FakeProgram program)
    {
        lock (programs) programs[name] = program;
    }

    // An opaque id for the same bytes on stdin or in the working folder. GitTests checks real Git ids.
    public async Task<int> HashObject(ProgramIo io, CancellationToken killed)
    {
        if (!io.Arguments.Contains("hash-object")) return 1;
        using var file = io.Arguments.Contains("--stdin") ? null : files.OpenRead(io.WorkingFolder / io.Arguments[^1]);
        var digest = await System.Security.Cryptography.SHA256.HashDataAsync(file ?? io.Input, killed);
        await io.Output.WriteAsync(System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(digest)), killed);
        return 0;
    }

    /// <summary>The sites beside this system, none unless a test gives some.</summary>
    public FakeSites? Sites { get; set; }
    ISites? IProcesses.Sites => Sites;

    public StartResult Start(StartSpec spec) => Start(spec, null);

    StartResult Start(StartSpec spec, Meter? group)
    {
        if (spec.Site is { } site)
        {
            if (Sites?.List().Any(s => s.Id == site) != true) return new StartResult.NotStarted(StartFailure.NotFound, $"'{site}' is not on this computer");
            if (!spec.WorkingFolder.Text.StartsWith('/')) return new StartResult.NotStarted(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is no folder there");
        }
        else if (files.Stat(spec.WorkingFolder) is not { Kind: EntryKind.Folder })
            return new StartResult.NotStarted(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is not a folder");
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        FakeProgram? program;
        lock (programs) programs.TryGetValue(spec.Program, out program);
        if (spec.Site is not null)
        {
            program ??= (_, _) => Task.FromResult(127);   // the shell there started, and found none
            if (group is not null) lock (accounting) group.Partial = true;
        }
        if (program is null) return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is no program here");
        var taken = spec with { Arguments = [.. spec.Arguments], Environment = new Dictionary<string, string>(spec.Environment) };   // as a system copies them
        return new StartResult.Started(new FakeTree(Interlocked.Increment(ref lastId), program, taken, group, this));
    }

    public IReadOnlyDictionary<string, string> RequiredEnvironment { get; set; } = new Dictionary<string, string>();

    /// <summary>As Windows, the system that ships, unless a test stands in for a case-sensitive one.</summary>
    public StringComparison VariableNames { get; set; } = StringComparison.OrdinalIgnoreCase;

    /// <summary>False stands in for a system that cannot ask a program to stop.</summary>
    public bool Asks { get; set; } = true;

    /// <summary>A program's write returns only once its starter has read it, as on a pipe with no room of its own.</summary>
    public bool Unbuffered { get; set; }

    public TimeProvider Clock { get; init; } = new FakeClock();
    public IGroup OpenGroup() => new Group(new FakePlace(this), Clock);

    sealed class FakePlace(FakeProcesses processes) : IGroupPlace
    {
        readonly Meter meter = new();

        public StartResult Start(StartSpec spec) => processes.Start(spec, meter);

        public Usage Measure()
        {
            lock (processes.accounting) return meter.Reading();
        }

        public void Dispose() { }
    }

    /// <summary>What a group has used (memory now and at peak, processor time, processes alive). Changed under the processes' one
    /// accounting lock.</summary>
    sealed class Meter
    {
        long memory, peak;
        TimeSpan processor;
        int processes;

        public bool Partial;

        public void Add(long bytes, TimeSpan time, int alive)
        {
            (memory, processor, processes) = (memory + bytes, processor + time, processes + alive);
            peak = Math.Max(peak, memory);
        }

        public Usage Reading() => new(memory, peak, processor, processes) { Partial = Partial };
    }

    sealed class FakeTree : ITree
    {
        const int SignalCode = 130;   // a program the signal ended, as a shell reports one its interrupt ended
        readonly Pipe input = new(), output, error;
        readonly CancellationTokenSource killed = new();
        readonly List<Func<Task>> handlers = [];   // the program's own, for the signal it took
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly Meter[] meters;   // its group's and the machine's
        readonly FakeProcesses processes;
        readonly object gate = new();   // the ask, a kill and the end, one at a time
        enum End { None, Killed, Itself, BySignal }
        End end;   // what ended it first, decided once: as the system keeps a code set first
        bool asked;
        Task? disposing;   // one disposal, which a second awaits
        long committed;

        public FakeTree(int id, FakeProgram program, StartSpec spec, Meter? group, FakeProcesses processes)
        {
            (Id, this.processes) = (id, processes);
            var room = processes.Unbuffered ? new PipeOptions(pauseWriterThreshold: 1, resumeWriterThreshold: 1) : PipeOptions.Default;
            (output, error) = (new(room), new(room));
            meters = group is null ? [processes.all] : [group, processes.all];
            Use(0, TimeSpan.Zero, 1);
            Input = new InputStream(input.Writer, exited.Task);
            Output = output.Reader.AsStream();
            Error = error.Reader.AsStream();
            var io = new ProgramIo(spec.Arguments, spec.Environment, spec.WorkingFolder, input.Reader.AsStream(),
                new ProgramOutput(output.Writer.AsStream(), killed.Token), new ProgramOutput(error.Writer.AsStream(), killed.Token),
                TakeStopSignal: handler =>
                {
                    lock (gate) handlers.Add(handler);
                },
                Commit: bytes =>
                {
                    Use(bytes, TimeSpan.Zero, 0);
                    Interlocked.Add(ref committed, bytes);
                },
                Busy: span => Use(0, span, 0)) { Site = spec.Site };
            _ = Task.Run(async () =>
            {
                int code;
                try { code = await program(io, killed.Token); }
                catch (OperationCanceledException) when (killed.IsCancellationRequested) { code = 1; }
                catch (Exception) { code = 1; }   // a program that throws ends with a failure, as one the runtime ends would
                Exit exit;
                lock (gate)
                {
                    if (end == End.None) end = End.Itself;
                    exit = end switch
                    {
                        End.Killed => new(ExitKind.Killed, code),
                        End.BySignal => new(ExitKind.Stopped, SignalCode),
                        _ => new(asked ? ExitKind.Stopped : ExitKind.Finished, code),
                    };
                }
                await output.Writer.CompleteAsync();
                await error.Writer.CompleteAsync();
                await input.Reader.CompleteAsync();
                Use(-Interlocked.Exchange(ref committed, 0), TimeSpan.Zero, -1);   // what it held goes with it
                exited.TrySetResult(exit);
            });
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited => exited.Task;

        void Use(long bytes, TimeSpan processor, int alive)
        {
            lock (processes.accounting)
                foreach (var meter in meters) meter.Add(bytes, processor, alive);
        }

        public void Kill()
        {
            lock (gate)
            {
                if (end != End.None) return;   // it ended, or a kill came already
                end = End.Killed;
            }
            EndProgram();
        }

        public bool RequestStop()
        {
            Func<Task>[] taking;
            lock (gate)
            {
                if (!processes.Asks || end != End.None) return false;
                if (asked) return true;
                asked = true;
                taking = [.. handlers];
                if (taking.Length == 0) end = End.BySignal;   // as the system's default handler ends a program
            }
            if (taking.Length == 0) EndProgram();
            foreach (var handler in taking) _ = Task.Run(handler);   // apart: one that blocks or throws holds up no stop
            return true;
        }

        /// <summary>Ends the program even where it waits to write output nobody reads (its writes are refused from now on, see
        /// <see cref="ProgramOutput"/>), or to read input nobody writes.</summary>
        void EndProgram()
        {
            killed.Cancel();
            input.Reader.CancelPendingRead();
        }

        public ValueTask DisposeAsync()
        {
            lock (gate) disposing ??= Task.Run(Disposing);
            return new(disposing);
        }

        async Task Disposing()
        {
            Kill();
            await Exited;
            await Input.DisposeAsync();
            await Output.DisposeAsync();
            await Error.DisposeAsync();   // the kill's source holds nothing to release, and a group's kill may still reach it
        }
    }

    /// <summary>A program's output as it writes it: every write and flush also ends at its kill, so a killed program writes
    /// nothing, however often it tries (a runtime flushing its writer on the way out among them), as a killed process cannot;
    /// closed by the program, it ends for the reader.</summary>
    sealed class ProgramOutput(Stream pipe, CancellationToken killed) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, killed);
            await pipe.WriteAsync(buffer, either.Token).ConfigureAwait(false);
        }

        public override async Task FlushAsync(CancellationToken ct)
        {
            using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, killed);
            await pipe.FlushAsync(either.Token).ConfigureAwait(false);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override void Write(byte[] buffer, int offset, int count) =>
            WriteAsync(buffer, offset, count, default).GetAwaiter().GetResult();
        public override void Flush() => FlushAsync(default).GetAwaiter().GetResult();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) pipe.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>The program's input as the caller writes it: refused as a broken pipe once the program ended, a write
    /// then waiting included; after the caller disposed it, as a disposed stream.</summary>
    sealed class InputStream(PipeWriter writer, Task ended) : Stream
    {
        readonly object gate = new();
        bool closed, writing;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <summary>The input ends: a write waiting is let go to be refused, and the program reads its end.</summary>
        public void End()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                if (writing)
                {
                    writer.CancelPendingFlush();   // the waiting write completes the writer as it leaves
                    return;
                }
            }
            writer.Complete();
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(closed, this);
                if (ended.IsCompleted) throw new IOException("the program has ended");
                writing = true;
            }
            FlushResult result;
            bool ending;
            try
            {
                result = await writer.WriteAsync(buffer, ct).ConfigureAwait(false);
            }
            finally
            {
                lock (gate) (writing, ending) = (false, closed);
                if (ending) writer.Complete();
            }
            if (ending) throw new IOException("the input has ended");
            if (result.IsCompleted) throw new IOException("the program has ended");
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override void Write(byte[] buffer, int offset, int count) =>
            WriteAsync(buffer, offset, count, default).GetAwaiter().GetResult();
        public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;   // each write is delivered as it is written
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) End();
            base.Dispose(disposing);
        }
    }
}
