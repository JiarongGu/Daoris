using System.Collections.Immutable;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed class CodexDriver(ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = new("codex")
    {
        Models = models, AcceptsNamedModels = models.IsEmpty, ReportsFullTier = true, Seeding = Seeding.Plain, Resumes = true, MidTurn = true,
        LaunchVariables = [Launch.AccountHome, "PATH"], ReadOnly = true, Family = "GPT",
        Catches = Enum.GetValues<ActClass>().ToImmutableDictionary(c => c, c => c == ActClass.Door ? Catch.Decided : Catch.Seen)
    };

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.AccountHome, Login.ReadAsync, ReportsPercent: true);

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async (required, token) =>
        {
            var launch = Launch.For(await Home.ResolveAsync(start, required, machine, token).ConfigureAwait(false), required);
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new CodexRun(launch, sink, machine, program, clock));
        }, ct);
}
