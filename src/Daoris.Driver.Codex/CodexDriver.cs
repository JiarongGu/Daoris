using System.Collections.Immutable;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed class CodexDriver(ImmutableArray<Model> models, TimeProvider clock, int? namedModelWindow = null) : IDriver
{
    readonly Card card = Launch.Describe(models) with { NamedModelWindow = namedModelWindow };

    public Card Describe() => card;

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async token =>
        {
            var required = await machine.EnvironmentAsync(token).ConfigureAwait(false);
            var launch = Launch.For(start, StreamRun.Value(required));
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new CodexRun(launch, sink, machine, program, clock));
        }, ct);
}
