using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;

namespace Daoris.Driver.Codex.Tests;

sealed partial class Server : StandaloneCodexServer
{
    public static IDriver Driver(TimeProvider clock) => new CodexDriver([new("requested", 200_000)], clock);
    public readonly Captures.Machine Machine;
    public readonly List<ActId> Effects = [];
    public Func<CancellationToken, Task>? Reading { get; set; }
    public Action<CancellationToken>? Preparing { get; set; }
    public bool LoseExit { get; set; }

    public Server() : base(Patience.Token) => Machine = new StandIn(this, Files, Processes);

    sealed class StandIn(Server server, MemoryFiles files, FakeProcesses processes)
        : Captures.Machine(files, processes, new MemoryPaths(), processes.Clock)
    {
        public override Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
            path == "/alias" ? Task.FromResult(new CallResult<FileEntry>(null, Value: new(true, 0, default, "/cast")))
                : base.StatAsync(path, ct);

        public override Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct)
        {
            server.Preparing?.Invoke(ct);
            return base.EnvironmentAsync(ct);
        }

        public override async Task<int> EndedAsync(string name, CancellationToken ct)
        {
            // Lose the receipt only after Play has checked EOF.
            var exit = await base.EndedAsync(name, ct);
            return server.LoseExit ? throw new OperationCanceledException() : exit;
        }

        public override async Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct)
        {
            if (server.Reading is { } reading) await reading(ct).WaitAsync(Patience.Token);
            return await base.ReadFilesAsync(folder, suffix, ct);
        }

        public override async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
            IReadOnlyDictionary<string, string> env, ProgramGrace grace, CancellationToken ct)
        {
            await files.CreateFolderAsync(FilePath.Parse(folder));
            return await base.StartAsync(program, args, folder, env, grace, ct);
        }
    }
}
