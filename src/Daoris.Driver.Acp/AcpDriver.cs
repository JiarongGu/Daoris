using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>The driver of a described program. A run is one new session, seeded with the plain rendering. Its card promises what the description does,
/// and the runtime ends a session whose program goes beyond that.</summary>
public sealed class AcpDriver(AcpProgram program, TimeProvider clock) : IDriver
{
    static readonly AcpStart AsItIs = new([]);

    readonly AcpDialect dialect = program.Dialect();

    readonly Card card = new(program.Name)
    {
        Models = program.Models, AcceptsNamedModels = true, Seeding = Seeding.Plain,
        Family = program.Family, Families = program.Families, LaunchVariables = ["PATH"],
        Own = (program.Asks ?? AsItIs).Classes.Distinct().ToImmutableDictionary(of => of, _ => Hold.Waits),
        ReadOnly = [.. (program.ReadOnly ?? AsItIs).Classes.Distinct()],
    };

    public Card Describe() => card;
    // With no variable to move its home, a program has only its own there.
    public AccountAccess Accounts { get; } = new(program.Home, new AcpAccounts(program, clock).ReadAsync)
        { SiteHome = program.Home is null ? "~" : program.SiteHome, Environment = program.Environment };

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) => StreamRun.StartAsync(machine, clock, async (required, token) =>
    {
        if (start.Mark != null) throw new MarkRefusedException();
        // A role that allows everything gets the program as the person would start it.
        var how = (start.ReadOnly ? program.ReadOnly : OwnRules.Classes.All(start.Allows) ? AsItIs : program.Asks)
            ?? throw new NotSupportedException($"{program.Name} is not described as one that {(start.ReadOnly ? "can only read" : "asks first")}");
        // The way it is started comes last: the promise rests on it, whatever a role's own variables say.
        var environment = required.Start(program.Environment, start.Env, how.Environment);
        var setup = await AcpSetup.ReadAsync(new(machine, required, start, token), program.Name, environment).ConfigureAwait(false) with { Meta = how.Meta?.DeepClone().AsObject() };
        return new(program.Command[0], [.. program.Command[1..], .. how.Arguments], start.Folder, environment,
            started => new AcpRun(start, dialect, sink, machine, required, started, clock) { Mode = how.Mode, Fixed = program.Only?.Name, Setup = setup });
    }, ct);
}
