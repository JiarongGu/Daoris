using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public sealed class ClaudeDriver(string accountHome, ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    readonly Card card = new("claude")
    {
        AcceptsNamedModels = models.IsEmpty, LaunchVariables = string.IsNullOrEmpty(accountHome) ? [Launch.Home, "PATH"] : [],
        Models = models, Family = "Claude", Seeding = Seeding.Plain, Resumes = true, MidTurn = false, DeliversRefusalReason = true, ReadOnly = true,
        Catches = Enum.GetValues<ActClass>().ToImmutableDictionary(c => c,
            c => c is ActClass.Write or ActClass.Door ? Catch.Decided : Catch.Seen)
    };

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.Home, new Login(clock).ReadAsync);

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async token =>
        {
            if (start.Mark != null && !Guid.TryParseExact(start.Mark, "D", out _)) throw new MarkRefusedException();
            var required = await machine.EnvironmentAsync(token).ConfigureAwait(false);
            var launch = Launch.For(start, accountHome, StreamRun.Value(required));
            if (start.Mark != null)
            {
                var stat = await machine.StatAsync(launch.Transcript, token).ConfigureAwait(false);
                if (stat.Fault is { } fault) throw new HalFault(fault, stat.Reason);
                if (stat.Value is not { Folder: false }) throw new MarkRefusedException();
            }
            var protocol = new Protocol(start.Run, launch.SessionId) { Doors = launch.Doors, ReadOnly = start.ReadOnly };
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new ClaudeRun(protocol, start.Plain, start.Mark != null, card, sink, machine, program, clock));
        }, ct);
}
