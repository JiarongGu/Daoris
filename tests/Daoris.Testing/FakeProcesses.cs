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
        FakeProgram? program;
        lock (programs) programs.TryGetValue(spec.Program, out program);
        if (program is null) return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is no program here");
        if (files.StatAsync(spec.WorkingFolder).AsTask().Result is not { Kind: EntryKind.Folder })
            return new StartResult.NotStarted(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is not a folder");
        return new StartResult.Started(new FakeTree(Interlocked.Increment(ref lastId), program, spec));
    }

    sealed class FakeTree : ITree
    {
        readonly Pipe input = new(), output = new(), error = new();
        readonly CancellationTokenSource killed = new();
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeTree(int id, FakeProgram program, StartSpec spec)
        {
            Id = id;
            Input = input.Writer.AsStream();
            Output = output.Reader.AsStream();
            Error = error.Reader.AsStream();
            var io = new ProgramIo(spec.Arguments, spec.Environment, spec.WorkingFolder, input.Reader.AsStream(), output.Writer.AsStream(), error.Writer.AsStream());
            _ = Task.Run(async () =>
            {
                int code;
                try { code = await program(io, killed.Token); }
                catch (OperationCanceledException) when (killed.IsCancellationRequested) { code = -1; }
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

        public void Kill()
        {
            if (!exited.Task.IsCompleted) killed.Cancel();
        }

        public async ValueTask DisposeAsync()
        {
            Kill();
            await Exited;
            killed.Dispose();
        }
    }
}
