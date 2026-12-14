using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

internal interface ICapture
{
    void Sending(string line);
    void Received(string line, bool stdout);
    void Permission(Request request, string tool);
}

public sealed class ClaudeDriver(string accountHome, ImmutableArray<Model> models, TimeProvider clock) : IDriver
{
    internal ICapture? Capture { get; init; }

    readonly Card card = new("claude")
    {
        Models = models, Seeding = Seeding.Plain, Resumes = true, MidTurn = false,
        Catches = Enum.GetValues<ActClass>().ToImmutableDictionary(c => c,
            c => c is ActClass.Write or ActClass.Door ? Catch.Decided : Catch.Seen)
    };

    public Card Describe() => card;

    public async Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (start.Harness != Harness.Full) throw new NotSupportedException("Claude requires full mode");
        if (start.Mark != null && !Guid.TryParseExact(start.Mark, "D", out _)) throw new MarkRefusedException();
        var required = await machine.EnvironmentAsync(ct).ConfigureAwait(false);
        var launch = Launch.For(start, accountHome, Value(required));
        if (start.Mark != null)
        {
            var stat = await machine.StatAsync(launch.Transcript, ct).ConfigureAwait(false);
            if (stat.Fault is { } fault) throw new HalFault(fault, stat.Reason);
            if (stat.Value is not { Folder: false }) throw new MarkRefusedException();
        }
        var protocol = new Protocol(start.Run, launch.SessionId) { Doors = launch.Doors };
        var program = Value(await machine.StartAsync(launch.Program, launch.Arguments, launch.Folder, launch.Environment, ct).ConfigureAwait(false));
        ClaudeRun run;
        try { run = new ClaudeRun(protocol, start.Plain, start.Mark != null, card, sink, machine, program, clock, Capture); }
        catch
        {
            try
            {
                await ClaudeRun.Bounded(clock, token => machine.KillAsync(program.Tree, token)).ConfigureAwait(false);
                await ClaudeRun.Bounded(clock, token => machine.EndedAsync(program.Tree, token)).ConfigureAwait(false);
            }
            finally { program.Streams?.Dispose(); }
            throw;
        }
        return await run.Open(ct).ConfigureAwait(false);
    }

    static T Value<T>(CallResult<T> result) where T : class => result.Fault is { } fault
        ? throw new HalFault(fault, result.Reason) : result.Value ?? throw new InvalidOperationException("missing Hal reply");
}
