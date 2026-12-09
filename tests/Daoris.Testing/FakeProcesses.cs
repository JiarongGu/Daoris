using System.IO.Pipelines;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A program of the stand-in: it reads and writes its streams and returns its code, and ends when it is killed.</summary>
public delegate Task<int> FakeProgram(ProgramIo io, CancellationToken killed);

/// <summary>The processes contract in memory, for the layers above to test on with no real process: a program is a name
/// registered with its logic, run on the pool over in-memory pipes; a working folder must be a folder of the files given.
/// Held to the system's rules by <see cref="ProcessesChecks"/>.</summary>
public sealed class FakeProcesses(IFiles files) : IProcesses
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
        return new StartResult.Started(new FakeTree(Interlocked.Increment(ref lastId), program, taken));
    }

    public IGroup OpenGroup() => new FakeGroup(this, ended: false);

    /// <summary>A group of the stand-in: the trees started in it and the groups opened in it, killed and disposed together.</summary>
    sealed class FakeGroup(FakeProcesses processes, bool ended) : IGroup
    {
        readonly object gate = new();
        readonly List<ITree> trees = [];
        readonly List<FakeGroup> groups = [];
        bool ended = ended;

        public StartResult Start(StartSpec spec)
        {
            lock (gate)
            {
                if (ended) return new StartResult.NotStarted(StartFailure.GroupEnded, "the group has ended");
                var result = processes.Start(spec);
                if (result is StartResult.Started started) trees.Add(started.Tree);
                return result;
            }
        }

        public IGroup OpenGroup()
        {
            lock (gate)
            {
                var group = new FakeGroup(processes, ended);
                groups.Add(group);
                return group;
            }
        }

        public void Kill()
        {
            var (inside, below) = Members();
            foreach (var tree in inside) tree.Kill();
            foreach (var group in below) group.Kill();
        }

        public async ValueTask DisposeAsync()
        {
            lock (gate) ended = true;
            Kill();
            var (inside, below) = Members();
            foreach (var group in below) await group.DisposeAsync();
            foreach (var tree in inside) await tree.Exited;   // each tree is its starter's to dispose
        }

        (List<ITree>, List<FakeGroup>) Members()
        {
            lock (gate) return ([.. trees], [.. groups]);
        }
    }

    sealed class FakeTree : ITree
    {
        readonly Pipe input = new(), output = new(), error = new();
        readonly CancellationTokenSource killed = new();
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int disposed;

        public FakeTree(int id, FakeProgram program, StartSpec spec)
        {
            Id = id;
            Input = new InputStream(input.Writer, exited.Task);
            Output = output.Reader.AsStream();
            Error = error.Reader.AsStream();
            var io = new ProgramIo(spec.Arguments, spec.Environment, spec.WorkingFolder, input.Reader.AsStream(), output.Writer.AsStream(), error.Writer.AsStream());
            _ = Task.Run(async () =>
            {
                int code;
                try { code = await program(io, killed.Token); }
                catch (OperationCanceledException) when (killed.IsCancellationRequested) { code = 1; }
                catch (Exception) { code = 1; }   // a program that throws ends with a failure, as one the runtime ends would
                await output.Writer.CompleteAsync();
                await error.Writer.CompleteAsync();
                await input.Reader.CompleteAsync();
                exited.TrySetResult(new Exit(killed.IsCancellationRequested ? ExitKind.Killed : ExitKind.Finished, code));
            });
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited => exited.Task;

        /// <summary>Ends the program even where it waits to write output nobody reads, or to read input nobody writes.</summary>
        public void Kill()
        {
            if (exited.Task.IsCompleted || Volatile.Read(ref disposed) == 1) return;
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
            await Error.DisposeAsync();
            killed.Dispose();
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
        public override Task FlushAsync(CancellationToken ct) => ended.IsCompleted ? Task.FromException(new IOException("the program has ended")) : Task.CompletedTask;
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
