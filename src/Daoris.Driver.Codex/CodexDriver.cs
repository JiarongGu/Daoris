using System.Collections.Immutable;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed class CodexDriver(ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = Launch.Describe(models);

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.AccountHome, Login.ReadAsync, ReportsPercent: true);

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async token =>
        {
            var required = await machine.EnvironmentAsync(token).ConfigureAwait(false);
            var environment = StreamRun.Value(required);
            var launch = Launch.For(await Home.ResolveAsync(start, machine, token).ConfigureAwait(false), environment);
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new CodexRun(launch, sink, machine, program, clock));
        }, ct);
}
