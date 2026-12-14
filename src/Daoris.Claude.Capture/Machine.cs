using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

sealed class Machine(IFiles files, IProcesses processes) : IMachine, IAsyncDisposable
{
    ITree? tree;
    public string[] Arguments { get; private set; } = [];

    public async Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct)
    {
        var entry = await files.StatAsync(FilePath.Parse(path.Replace('\\', '/'))).AsTask().WaitAsync(ct);
        return new(null, Value: entry is { } item ? new(item.Kind == EntryKind.Folder, item.Length, item.Modified) : null);
    }

    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new CallResult<IReadOnlyDictionary<string, string>>(null, Value: processes.RequiredEnvironment));

    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Arguments = [.. args];
        var start = processes.Start(new(program, args, env, FilePath.Parse(folder.Replace('\\', '/'))));
        if (start is StartResult.NotStarted no) throw new InvalidDataException($"Cannot start claude ({no.Why}). Check PATH and the working folder.");
        tree = ((StartResult.Started)start).Tree;
        var streams = new ProgramStreams(tree.Input, tree.Output, tree.Error, () => _ = tree.DisposeAsync());
        return Task.FromResult(new CallResult<ProgramStarted>(null, Value: new(tree.Id.ToString(), tree.Id) { Streams = streams }));
    }

    public async Task<int> EndedAsync(string name, CancellationToken ct) => (await tree!.Exited.WaitAsync(ct)).Code;

    public Task<CallResult> StopAsync(string name, CancellationToken ct)
    {
        tree!.RequestStop();
        return Task.FromResult(new CallResult(null));
    }

    public Task<CallResult> KillAsync(string name, CancellationToken ct)
    {
        tree!.Kill();
        return Task.FromResult(new CallResult(null));
    }

    public async ValueTask DisposeAsync()
    {
        if (tree != null) await tree.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
