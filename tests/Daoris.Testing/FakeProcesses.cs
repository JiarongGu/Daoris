using System.IO.Pipelines;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A program of the stand-in: it reads and writes its streams and returns its code, and ends when it is killed.</summary>
public delegate Task<int> FakeProgram(ProgramIo io, CancellationToken killed);

/// <summary>The processes contract in memory, for the layers above to test on with no real process: a program is a name
/// registered with its logic, run on the pool over in-memory pipes; a working folder must be a folder of the files given.
/// What a program commits and the processor time it says it used are counted, by its tree and by each group around it.
/// Its stop waits on the clock given, and its readings are taken on it. Held to the system's rules by
/// <see cref="ProcessesChecks"/>.</summary>
public sealed class FakeProcesses(IFiles files, TimeProvider? time = null) : IProcesses
{
    readonly Dictionary<string, FakeProgram> programs = [];
    readonly TimeProvider clock = time ?? TimeProvider.System;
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
        return new StartResult.Started(new FakeTree(Interlocked.Increment(ref lastId), program, taken, clock, around));
    }

    public IGroup OpenGroup() => new Group(new FakePlace(this, null));

    /// <summary>A group's place in memory: it counts what its programs and its places' programs use.</summary>
    sealed class FakePlace(FakeProcesses owner, FakePlace? around) : IGroupPlace
    {
        readonly Meter meter = new();

        IReadOnlyList<Meter> Chain() => around is null ? [meter] : [.. around.Chain(), meter];

        public StartResult Start(StartSpec spec) => owner.Start(spec, Chain());

        public IGroupPlace Open() => new FakePlace(owner, this);

        public Usage Measure() => meter.Reading(owner.clock);

        public void Dispose() { }
    }

    /// <summary>What a tree or a group has used: memory now and at peak, processor time, processes alive.</summary>
    sealed class Meter
    {
        long memory, peak;
        TimeSpan processor;
        int processes;

        public void Add(long bytes, TimeSpan time, int alive)
        {
            lock (this)
            {
                (memory, processor, processes) = (memory + bytes, processor + time, processes + alive);
                peak = Math.Max(peak, memory);
            }
        }

        public Usage Reading(TimeProvider clock)
        {
            lock (this) return new(clock.GetElapsedTime(0, clock.GetTimestamp()), memory, peak, processor, processes);
        }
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
        readonly object gate = new();   // every step of a stop or a kill, and the end, one at a time
        enum End { None, Killed, Itself, BySignal }
        End end;   // what ended it first, decided once: as the system keeps a code set first
        bool asked, inputEnded, signalled, takes;
        Task<Exit>? stopping;
        Task? disposing;   // one disposal, which a second awaits
        long committed;
        Usage? last;

        public FakeTree(int id, FakeProgram program, StartSpec spec, TimeProvider time, IReadOnlyList<Meter> around)
        {
            (Id, this.time) = (id, time);
            meters = [new Meter(), .. around];
            Use(0, TimeSpan.Zero, 1);
            Input = inputStream = new InputStream(input.Writer, exited.Task);
            Output = output.Reader.AsStream();
            Error = error.Reader.AsStream();
            var io = new ProgramIo(spec.Arguments, spec.Environment, spec.WorkingFolder, input.Reader.AsStream(), output.Writer.AsStream(), error.Writer.AsStream(),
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
                    Interlocked.Add(ref committed, bytes);
                    Use(bytes, TimeSpan.Zero, 0);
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

        void Use(long bytes, TimeSpan processor, int alive)
        {
            foreach (var meter in meters) meter.Add(bytes, processor, alive);
        }

        public Usage Measure()
        {
            lock (gate) return last ?? meters[0].Reading(time);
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

        /// <summary>Ends the program even where it waits to write output nobody reads, or to read input nobody writes.</summary>
        void EndProgram()
        {
            killed.Cancel();
            output.Writer.CancelPendingFlush();
            error.Writer.CancelPendingFlush();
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
            lock (gate) last = meters[0].Reading(time);
            await Input.DisposeAsync();
            await Output.DisposeAsync();
            await Error.DisposeAsync();   // the kill's source holds nothing to release, and a group's kill may still reach it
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
