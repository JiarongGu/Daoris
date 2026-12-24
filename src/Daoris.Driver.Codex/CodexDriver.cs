using System.Collections.Immutable;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Codex;

public sealed class CodexDriver(ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = new("codex")
    {
        Models = models, AcceptsNamedModels = models.IsEmpty, Seeding = Seeding.Plain, Resumes = true, MidTurn = true,
        LaunchVariables = [Launch.AccountHome, "PATH"], Family = "GPT",
        // The sandbox is read-only, so what would change a file asks first. A command that stays inside it asks no one.
        Own = Launch.Without.Keys.ToImmutableDictionary(of => of, _ => Hold.Omits).Add(ActClass.Write, Hold.Waits).Add(ActClass.Helper, Hold.Absent),
        ReadOnly = [ActClass.Read, ActClass.Run, ActClass.Fetch],
    };

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.AccountHome, Login.ReadAsync, ReportsPercent: true) { SiteHome = "~/.codex", ByCode = true };

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async (required, token) =>
        {
            var placed = await Home.ResolveAsync(start, required, machine, token).ConfigureAwait(false);
            var variables = required.Start(placed.Env);
            var setup = await Carried.ReadAsync(new(machine, required, placed, token), variables[Launch.AccountHome], variables,
                required.Names == StringComparison.OrdinalIgnoreCase).ConfigureAwait(false);
            var launch = Launch.For(placed, required, setup);
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new CodexRun(launch with { StartedWith = program.Variables }, sink, machine, program, clock));
        }, ct);
}
