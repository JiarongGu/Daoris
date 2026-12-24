using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime.Tests;

public sealed class ScriptedContract : DriverContract, IMachine
{
    readonly TaskCompletionSource launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<IReadOnlyList<string>> launches = [];
    bool live;

    protected override Trial Arrange(Scene scene, ActClass? act)
    {
        var driver = new Scripted("scripted", scene == Scene.Interrupt ? new TaskCompletionSource().Task : null,
            scene switch { Scene.RefusedMark => Scripted.RefusesMark, Scene.Broken => Scripted.Broken, _ => null },
            midTurn: true, acts: act is { } own && own != ActClass.Door ? [own, own] : [], resumes: true, probe: true,
            launch: scene == Scene.Cancel ? new TaskCompletionSource().Task : null, deliversReason: act != ActClass.Write);
        return new(driver, this, () => launches.Single(), () => driver.Happened, () => driver.Refusal, () => launches.Count, launched.Task, () => live);
    }

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<(string Name, bool Folder)>> ListAsync(string folder, CancellationToken ct) => throw new NotSupportedException();
    public Task<byte[]?> ReadFileAsync(string path, CancellationToken ct) => throw new NotSupportedException();
    public Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new CallResult<ProgramEnvironment>(null, Value: new(ImmutableDictionary<string, string>.Empty, StringComparison.Ordinal)));
    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, ProgramGrace grace, CancellationToken ct)
    {
        launches.Add(args);
        live = true;
        launched.TrySetResult();
        var started = new ProgramStarted("tree", 1) { Streams = new(Stream.Null, Stream.Null, Stream.Null, () => live = false) };
        return Task.FromResult(new CallResult<ProgramStarted>(null, Value: started));
    }
    public Task<int> EndedAsync(string tree, CancellationToken ct) => Task.FromResult(0);
    public Task EndAsync(string tree, CancellationToken ct) => throw new NotSupportedException();
}
