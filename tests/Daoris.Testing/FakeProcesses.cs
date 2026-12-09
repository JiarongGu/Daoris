using System.IO.Pipelines;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A program of the stand-in: it reads and writes its streams and returns its code, and ends when it is killed.</summary>
public delegate Task<int> FakeProgram(ProgramIo io, CancellationToken killed);

/// <summary>The processes contract in memory, for the layers above to test on with no real process: a program is a name
/// registered with its logic, run on the pool over in-memory pipes; a working folder must be a folder of the files given.
/// Its stop waits on the clock given. Held to the system's rules by <see cref="ProcessesChecks"/>.</summary>
public sealed class FakeProcesses(IFiles files, TimeProvider? time = null) : IProcesses
{
    readonly Dictionary<string, FakeProgram> programs = [];
    int lastId = 1000;

    public void Register(string name, FakeProgram program)
    {
        lock (programs) programs[name] = program;
    }

    public StartResult Start(StartSpec spec)
    {
        if (files.StatAsync(spec.WorkingFolder).AsTask().Result is not { Kind: EntryKind.Folder })
            return new StartResult.NotStarted(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is not a folder");
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        FakeProgram? program;
        lock (programs) programs.TryGetValue(spec.Program, out program);
        if (program is null) return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is no program here");
        var taken = spec with { Arguments = [.. spec.Arguments], Environment = new Dictionary<string, string>(spec.Environment) };   // as a system copies them
        return new StartResult.Started(new FakeTree(Interlocked.Increment(ref lastId), program, taken, time ?? TimeProvider.System));
    }

    public IGroup OpenGroup() => new Group(this);

    sealed class FakeTree : ITree
    {
        const int SignalCode = 130;   // a program the signal ended, as a shell reports one its interrupt ended
        readonly Pipe input = new(), output = new(), error = new();
        readonly CancellationTokenSource killed = new(), signal = new();
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly TimeProvider time;
        const int Runs = 0, KilledFirst = 1, EndedFirst = 2;
        int state;   // a kill or the program's own end, whichever came first, decided once: as the system keeps a code set first
        int asks, signalEnded, disposed;
        volatile bool takes;   // the program took the signal itself

        public FakeTree(int id, FakeProgram program, StartSpec spec, TimeProvider time)
        {
            (Id, this.time) = (id, time);
            Input = new InputStream(input.Writer, exited.Task);
            Output = output.Reader.AsStream();
            Error = error.Reader.AsStream();
            var io = new ProgramIo(spec.Arguments, spec.Environment, spec.WorkingFolder, input.Reader.AsStream(), output.Writer.AsStream(), error.Writer.AsStream(),
                TakeStopSignal: () =>
                {
                    takes = true;
                    return signal.Token;
                });
            _ = Task.Run(async () =>
            {
                int code;
                try { code = await program(io, killed.Token); }
                catch (OperationCanceledException) when (killed.IsCancellationRequested) { code = 1; }
                catch (Exception) { code = 1; }   // a program that throws ends with a failure, as one the runtime ends would
                if (Volatile.Read(ref signalEnded) == 1) code = SignalCode;
                var kind = Interlocked.CompareExchange(ref state, EndedFirst, Runs) == KilledFirst ? ExitKind.Killed
                    : Volatile.Read(ref asks) > 0 ? ExitKind.Stopped : ExitKind.Finished;
                await output.Writer.CompleteAsync();
                await error.Writer.CompleteAsync();
                await input.Reader.CompleteAsync();
                exited.TrySetResult(new Exit(kind, code));
            });
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited => exited.Task;

        public void Kill()
        {
            if (Interlocked.CompareExchange(ref state, KilledFirst, Runs) == Runs) End();   // else it ended, or a kill came already
        }

        public void RequestStop()
        {
            if (exited.Task.IsCompleted) return;
            if (Interlocked.Increment(ref asks) == 1) input.Writer.Complete();   // the input ends
            else if (takes) signal.Cancel();
            else if (Interlocked.Exchange(ref signalEnded, 1) == 0) End();   // as the system's default handler ends a program
        }

        public Task<Exit> StopAsync(TimeSpan grace) => Stopping.Within(this, grace, time);

        /// <summary>Ends the program even where it waits to write output nobody reads, or to read input nobody writes.</summary>
        void End()
        {
            killed.Cancel();
            output.Writer.CancelPendingFlush();
            error.Writer.CancelPendingFlush();
            input.Reader.CancelPendingRead();
        }

        public async ValueTask DisposeAsync()
        {
            Kill();
            await Exited;
            if (Interlocked.Exchange(ref disposed, 1) == 1) return;
            await Input.DisposeAsync();
            await Output.DisposeAsync();
            await Error.DisposeAsync();   // the kill's source holds nothing to release, and a group's kill may still reach it
        }
    }

    /// <summary>The program's input as the caller writes it: refused, as a broken pipe is, once the program ended.</summary>
    sealed class InputStream(PipeWriter writer, Task ended) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            if (ended.IsCompleted) throw new IOException("the program has ended");
            if ((await writer.WriteAsync(buffer, ct)).IsCompleted) throw new IOException("the program has ended");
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
            if (disposing) writer.Complete();
            base.Dispose(disposing);
        }
    }
}
