using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed class CodexDriver(ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = Launch.Describe(models);
    public ICodexProbe? Probe { get; init; }

    public Card Describe() => card;

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async token =>
        {
            var required = await machine.EnvironmentAsync(token).ConfigureAwait(false);
            var environment = StreamRun.Value(required);
            var launch = Launch.For(await Home.ResolveAsync(start, machine, token).ConfigureAwait(false), environment);
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment, program =>
            {
                if (Probe is null) return new CodexRun(launch, sink, machine, program, clock);
                Probe.Launched(launch.Environment[Launch.AccountHome]);
                return new ProbeRun(launch, sink, machine, program, clock, Probe);
            });
        }, ct);
}
