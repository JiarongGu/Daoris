using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Captures;

class Machine(IFiles files, IProcesses processes, IPaths paths) : IMachine, IAsyncDisposable
{
    ITree? tree;
    Task? release;
    protected bool LiveTree => tree != null && (release is null || !tree.Exited.IsCompleted);
    public StartSpec Start { get; private set; } = null!;
    public int? Exit { get; private set; }

    public virtual async Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct)
    {
        var entry = await files.StatAsync(FilePath.Parse(paths.Folder(path))).AsTask().WaitAsync(ct);
        return new(null, Value: entry is { } item ? new(item.Kind == EntryKind.Folder, item.Length, item.Modified, item.Resolved?.Text) : null);
    }

    public virtual async Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct)
    {
        var path = FilePath.Parse(paths.Folder(folder));
        if (await files.StatAsync(path).AsTask().WaitAsync(ct) is null) return [];
        var contents = new List<byte[]>();
        await foreach (var entry in files.ListAsync(path).WithCancellation(ct))
            if (entry.Kind == EntryKind.File && entry.Path.Name.Length >= suffix.Length &&
                paths.FolderComparer.Equals(entry.Path.Name[^suffix.Length..], suffix))
                contents.Add(await files.ReadAsync(entry.Path, ct) ?? throw new IOException("a listed file disappeared"));
        return contents;
    }

    public virtual Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new CallResult<ProgramEnvironment>(null, Value: new(processes.RequiredEnvironment, processes.VariableNames)));

    public virtual Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Start = new(program, args, env, FilePath.Parse(paths.Folder(folder)));
        var start = processes.Start(Start);
        if (start is StartResult.NotStarted no) throw new InvalidDataException($"Cannot start {program} ({no.Why}). Check PATH and the working folder.");
        tree = ((StartResult.Started)start).Tree;
        var streams = new ProgramStreams(tree.Input, tree.Output, tree.Error, () => release = tree.DisposeAsync().AsTask());
        return Task.FromResult(new CallResult<ProgramStarted>(null, Value: new(tree.Id.ToString(), tree.Id) { Streams = streams }));
    }

    public virtual async Task<int> EndedAsync(string name, CancellationToken ct)
    {
        var code = (await tree!.Exited.WaitAsync(ct)).Code;
        Exit = code;
        return code;
    }

    public virtual Task<CallResult> StopAsync(string name, CancellationToken ct) => Signal(tree!.RequestStop);

    public virtual Task<CallResult> KillAsync(string name, CancellationToken ct) => Signal(tree!.Kill);

    static Task<CallResult> Signal(Action send)
    {
        send();
        return Task.FromResult(new CallResult(null));
    }

    public async ValueTask DisposeAsync()
    {
        if (tree != null) await (release ??= tree.DisposeAsync().AsTask()).WaitAsync(TimeSpan.FromSeconds(5));
    }
}
