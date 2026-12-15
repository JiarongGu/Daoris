using System.Collections.Immutable;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed class CodexDriver(ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = Launch.Describe(models);

    public Card Describe() => card;

    public async Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (start.Mark != null) throw new MarkRefusedException();
        var required = await machine.EnvironmentAsync(ct).ConfigureAwait(false);
        var launch = Launch.For(start, StreamRun.Value(required));
        return await StreamRun.StartAsync(machine, clock, launch.Program, launch.Arguments, launch.Folder, launch.Environment,
            program => new CodexRun(launch, sink, machine, program, clock), ct).ConfigureAwait(false);
    }
}
