using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Claude;

public sealed class ClaudeDriver(string accountHome, ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = new("claude")
    {
        AcceptsNamedModels = models.IsEmpty, LaunchVariables = string.IsNullOrEmpty(accountHome) ? [Launch.Home, "PATH"] : [],
        Models = models.IsEmpty ? [new(Catalogue.Default, null)] : models, Family = "Claude", Seeding = Seeding.Plain, Resumes = true, MidTurn = false, DeliversRefusalReason = true,
        // The launch has every own tool ask, so each act waits, whatever the role says of its class.
        Own = OwnRules.Classes.ToImmutableDictionary(of => of, _ => Hold.Waits), ReadOnly = [ActClass.Read],
    };

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.Home, new Login(clock).ReadAsync) { SiteHome = "~/.claude" };

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async (required, token) =>
        {
            if (start.Mark != null && !Guid.TryParseExact(start.Mark, "D", out _)) throw new MarkRefusedException();
            var setup = await Carried.ReadAsync(new(machine, required, start, token)).ConfigureAwait(false);
            var launch = Launch.For(start, accountHome, required, setup);
            if (start.Mark != null)
            {
                var stat = await machine.StatAsync(launch.Transcript, token).ConfigureAwait(false);
                if (stat.Fault is { } fault) throw new HalFault(fault, stat.Reason);
                if (stat.Value is not { Folder: false }) throw new MarkRefusedException();
            }
            var protocol = new Protocol(start.Run, launch.SessionId) { Doors = launch.Doors, ReadOnly = start.ReadOnly, Resumes = start.Mark != null };
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new ClaudeRun(protocol, start.Plain, start.Cast.Effort, setup, sink, machine, program, clock));
        }, ct);
}
