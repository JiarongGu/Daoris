using System.IO.Pipelines;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A program of the stand-in: it reads and writes its streams and returns its code, and ends when it is killed.</summary>
public delegate Task<int> FakeProgram(ProgramIo io, CancellationToken killed);

/// <summary>The processes contract in memory, for the layers above to test on with no real process: a program is a name
/// registered with its logic, run on the pool over in-memory pipes; a working folder must be a folder of the files given.
/// What a program commits and the processor time it says it used are counted, by its tree and by each group around it;
/// a group's caps hold as a system's do, but for a processor share, which is kept and given back and holds nothing back.
/// Its stop waits on the clock given, and its readings are taken on it. Held to the system's rules by
/// <see cref="ProcessesChecks"/>.</summary>
public sealed class FakeProcesses(IFiles files, TimeProvider? time = null) : IProcesses
{
    readonly Dictionary<string, FakeProgram> programs = [];
    readonly TimeProvider clock = time ?? TimeProvider.System;
    readonly object accounting = new();   // every meter's counts and caps, changed one step at a time
    int lastId = 1000;

    public void Register(string name, FakeProgram program)
    {
        lock (programs) programs[name] = program;
    }

    public StartResult Start(StartSpec spec) => Start(spec, []);

    StartResult Start(StartSpec spec, IReadOnlyList<Meter> around)
    {
        if (files.StatAsync(spec.WorkingFolder).AsTask().Result is not { Kind: EntryKind.Folder })
            return new StartResult.NotStarted(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is not a folder");
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        FakeProgram? program;
        lock (programs) programs.TryGetValue(spec.Program, out program);
        if (program is null) return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is no program here");
        var taken = spec with { Arguments = [.. spec.Arguments], Environment = new Dictionary<string, string>(spec.Environment) };   // as a system copies them
        lock (accounting)
            if (around.FirstOrDefault(meter => meter.Full) is { } full)
            {
                full.Tell(CapKind.Processes, clock);
                return new StartResult.NotStarted(StartFailure.AtCap, "the group holds as many programs as its cap allows");
            }
        return new StartResult.Started(new FakeTree(Interlocked.Increment(ref lastId), program, taken, clock, around, accounting));
    }

    public IGroup OpenGroup() => new Group(new FakePlace(this, null));

    /// <summary>A group's place in memory: it counts what its programs and its places' programs use, and holds them to its caps.</summary>
    sealed class FakePlace(FakeProcesses owner, FakePlace? around) : IGroupPlace
    {
        readonly Meter meter = new();
        double? processors;   // its own share, as given

        IReadOnlyList<Meter> Chain() => around is null ? [meter] : [.. around.Chain(), meter];

        public StartResult Start(StartSpec spec) => owner.Start(spec, Chain());

        public IGroupPlace Open() => new FakePlace(owner, this);

        public Usage Measure()
        {
            lock (owner.accounting) return meter.Reading(owner.clock);
        }

        public Caps Cap(Caps caps)
        {
            lock (owner.accounting)
            {
                meter.Cap(caps, owner.clock);
                processors = caps.Processors;
                return caps with { Processors = Held() };
            }
        }

        double? Held() => processors is { } own ? Math.Min(own, around?.Effective() ?? own) : null;

        double? Effective() => Held() ?? around?.Effective();

        public event Action<CapReached>? Reached
        {
            add => meter.Reached += value;
            remove => meter.Reached -= value;
        }

        public void Dispose() { }
    }

    /// <summary>What a tree or a group has used (memory now and at peak, processor time, processes alive), and the caps it
    /// holds them to, each told once until set again. Changed under the processes' one accounting lock.</summary>
    sealed class Meter
    {
        readonly HashSet<CapKind> armed = [];
        long memory, peak;
        TimeSpan processor;
        int processes;
        Caps caps = new();

        public event Action<CapReached>? Reached;

        /// <summary>The caps in place of those before, each armed when set to a value it did not have; a notice set anew below
        /// what it holds tells at once.</summary>
        public void Cap(Caps given, TimeProvider clock)
        {
            Arm(CapKind.MemoryNotice, caps.MemoryNotice, given.MemoryNotice);
            Arm(CapKind.MemoryCeiling, caps.MemoryCeiling, given.MemoryCeiling);
            Arm(CapKind.Processes, caps.Processes, given.Processes);
            caps = given;
            if (given.MemoryNotice is { } notice && memory > notice) Tell(CapKind.MemoryNotice, clock);
        }

        void Arm(CapKind kind, long? was, long? now)
        {
            if (now is null) armed.Remove(kind);
            else if (now != was) armed.Add(kind);
        }

        public bool Full => caps.Processes is { } most && processes >= most;

        public bool Refuses(long bytes) => caps.MemoryCeiling is { } most && memory + bytes > most;

        public void Add(long bytes, TimeSpan time, int alive, TimeProvider clock)
        {
            (memory, processor, processes) = (memory + bytes, processor + time, processes + alive);
            peak = Math.Max(peak, memory);
            if (bytes > 0 && caps.MemoryNotice is { } notice && memory > notice) Tell(CapKind.MemoryNotice, clock);
        }

        public void Tell(CapKind kind, TimeProvider clock)
        {
            if (armed.Remove(kind)) CapReached.Tell(Reached, new(kind, clock.GetElapsedTime(0, clock.GetTimestamp())));
        }

        public Usage Reading(TimeProvider clock) => new(clock.GetElapsedTime(0, clock.GetTimestamp()), memory, peak, processor, processes);
    }

    sealed class FakeTree : ITree
    {
        const int SignalCode = 130;   // a program the signal ended, as a shell reports one its interrupt ended
        readonly Pipe input = new(), output = new(), error = new();
        readonly CancellationTokenSource killed = new();
        readonly List<Action> handlers = [];   // the program's own, for the signal it took
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly InputStream inputStream;
        readonly TimeProvider time;
        readonly Meter[] meters;   // its own, then each group's around it
        readonly object accounting;
        readonly object gate = new();   // every step of a stop or a kill, and the end, one at a time
        enum End { None, Killed, Itself, BySignal }
        End end;   // what ended it first, decided once: as the system keeps a code set first
        bool asked, inputEnded, signalled, takes;
        Task<Exit>? stopping;
        Task? disposing;   // one disposal, which a second awaits
        long committed;
        Usage? last;

        public FakeTree(int id, FakeProgram program, StartSpec spec, TimeProvider time, IReadOnlyList<Meter> around, object accounting)
        {
            (Id, this.time, this.accounting) = (id, time, accounting);
            meters = [new Meter(), .. around];
            Use(0, TimeSpan.Zero, 1);
            Input = inputStream = new InputStream(input.Writer, exited.Task);
            Output = output.Reader.AsStream();
            Error = error.Reader.AsStream();
            var io = new ProgramIo(spec.Arguments, spec.Environment, spec.WorkingFolder, input.Reader.AsStream(),
                new ProgramOutput(output.Writer.AsStream(), killed.Token), new ProgramOutput(error.Writer.AsStream(), killed.Token),
                TakeStopSignal: handler =>
                {
                    lock (gate)
                    {
                        takes = true;
                        handlers.Add(handler);
                    }
                },
                Commit: bytes =>
                {
                    if (!Use(bytes, TimeSpan.Zero, 0)) return false;
                    Interlocked.Add(ref committed, bytes);
                    return true;
                },
                Busy: span => Use(0, span, 0));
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

        /// <summary>Counted by its meter and each group's, unless a group's ceiling refuses the memory.</summary>
        bool Use(long bytes, TimeSpan processor, int alive)
        {
            lock (accounting)
            {
                if (bytes > 0 && meters.FirstOrDefault(meter => meter.Refuses(bytes)) is { } refusing)
                {
                    refusing.Tell(CapKind.MemoryCeiling, time);
                    return false;
                }
                foreach (var meter in meters) meter.Add(bytes, processor, alive, time);
                return true;
            }
        }

        public Usage Measure()
        {
            lock (gate) return last ?? Reading();
        }

        Usage Reading()
        {
            lock (accounting) return meters[0].Reading(time);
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

        public void RequestStop()
        {
            lock (gate)
                if (!inputEnded) EndInput();
                else Signal();
        }

        public Task<Exit> StopAsync(TimeSpan grace)
        {
            lock (gate) return stopping ??= Stopping.Within(new(Exited, EndInput, Signal, Kill), grace, time);
        }

        void EndInput()
        {
            lock (gate)
            {
                if (inputEnded || end != End.None) return;
                (inputEnded, asked) = (true, true);
            }
            inputStream.End();
        }

        void Signal()
        {
            lock (gate)
            {
                if (signalled || end != End.None) return;
                (signalled, asked) = (true, true);
                if (!takes) end = End.BySignal;   // as the system's default handler ends a program
            }
            if (!takes) EndProgram();
            else
            {
                Action[] taking;
                lock (gate) taking = [.. handlers];
                foreach (var handler in taking) _ = Task.Run(handler);   // apart: one that blocks or throws holds up no stop
            }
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
            lock (gate) last = Reading();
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
            await pipe.WriteAsync(buffer, either.Token);
        }

        public override async Task FlushAsync(CancellationToken ct)
        {
            using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, killed);
            await pipe.FlushAsync(either.Token);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, default).GetAwaiter().GetResult();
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

    /// <summary>The program's input as the caller writes it: refused, as a broken pipe is, once the program ended or its input
    /// ended, a write then waiting included.</summary>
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
                if (closed) throw new IOException("the input has ended");
                if (ended.IsCompleted) throw new IOException("the program has ended");
                writing = true;
            }
            FlushResult result;
            bool ending;
            try
            {
                result = await writer.WriteAsync(buffer, ct);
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
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, default).GetAwaiter().GetResult();
        public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;   // each write is delivered as it is written
        public override void Flush() => FlushAsync(default).GetAwaiter().GetResult();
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
