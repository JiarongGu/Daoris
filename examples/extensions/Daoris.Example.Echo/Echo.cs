using System.Text.Json;
using Daoris.Extension;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Example.Echo;

/// <summary>A provider that hands every brief straight back. Try a role, its tools and its settings without an account or a cost.</summary>
public sealed class Echo : IExtension<IReadOnlyList<IDriver>>, IDriver
{
    const string Name = "echo";

    public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => current.With(this);

    public Card Describe() => new(Name) { Models = [new(Name, 32_000)], Seeding = Seeding.Native };

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct)
    {
        sink.Report(new Report.Ready(Mark: null));
        return Task.FromResult<IRun>(new Run(start, sink));
    }

    sealed class Run(RunStart start, IRunSink sink) : IRun
    {
        int running;

        public Task Turn(int turn, Entry input, CancellationToken ct)
        {
            running = turn;
            sink.Report(new Report.Ran(turn, Name, start.Cast.Account, Name, Effort: null));
            sink.Report(new Report.Text(turn, input.Text));
            if (start.Doors.TryGetValue(RuntimeProtocol.HandBackDoor, out var door))
                sink.Report(door.Propose(new(start.Run, turn, RuntimeProtocol.HandBackDoor), RuntimeProtocol.HandBackDoor,
                    JsonSerializer.SerializeToElement(new { result = input.Text })));
            else End("yielded");
            return Task.CompletedTask;
        }

        // The answer to the one act a turn proposes.
        public Task Result(ActId act, ActEnd end, string text, CancellationToken ct)
        {
            if (act.Turn == running) End("yielded");
            return Task.CompletedTask;
        }

        public Task Interrupt(int turn, CancellationToken ct)
        {
            if (turn == running) End("interrupted");
            return Task.CompletedTask;
        }

        public Task Say(int turn, Entry message, CancellationToken ct)
        {
            sink.Report(new Report.SayNotTaken(message.N));
            return Task.CompletedTask;
        }

        public Task Decide(ActId act, bool allow, string? reason, CancellationToken ct) => Task.CompletedTask;

        void End(string reason)
        {
            var turn = running;
            running = 0;
            sink.Report(new Report.TurnEnded(turn, reason));
        }

        public ValueTask DisposeAsync()
        {
            sink.Report(new Report.RunEnded("closed"));
            return ValueTask.CompletedTask;
        }
    }
}
