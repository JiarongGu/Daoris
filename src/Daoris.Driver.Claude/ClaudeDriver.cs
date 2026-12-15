using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

internal interface ICapture
{
    Action<string> Close { set; }
    void Sending(string line);
    void Received(string line, bool stdout);
    bool Hold(Request request, string tool);
}

public sealed class ClaudeDriver(string accountHome, ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    internal ICapture? Capture { get; init; }

    readonly Card card = new("claude")
    {
        Models = models, Seeding = Seeding.Plain, Resumes = true, MidTurn = false, DeliversRefusalReason = true,
        Catches = Enum.GetValues<ActClass>().ToImmutableDictionary(c => c,
            c => c is ActClass.Write or ActClass.Door ? Catch.Decided : Catch.Seen)
    };

    public Card Describe() => card;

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
            var protocol = new Protocol(start.Run, launch.SessionId) { Doors = launch.Doors };
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new ClaudeRun(protocol, start.Plain, start.Mark != null, card, sink, machine, program, clock, Capture));
        }, ct);
}
