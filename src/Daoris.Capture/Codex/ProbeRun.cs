using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

using Daoris.Driver.Codex;

namespace Daoris.Captures.Codex;

// Observe what production would send before delaying its decision on the real pipes.
sealed class ProbeRun(Launch launch, IMachine machine, ProgramStarted program, Scenario scenario, CodexFindings findings)
    : CodexRun(launch, scenario, machine, program, TimeProvider.System, scenario)
{
    Protocol? previous;
    string? stale;
    readonly TaskCompletionSource receipt = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override void Apply(Reading read)
    {
        if (state?.Turn != null && read.State.Turn == null) previous = state;
        if (read.Reports is [Report.ActProposed { Class: not ActClass.Door } act] && read.Lines is [var answer])
        {
            var frame = JsonElement.Parse(answer);
            var id = frame.GetProperty("id");
            if (frame.GetProperty("result").GetProperty("decision").GetString() != "accept")
                throw new InvalidDataException("Unexpected production approval.");
            findings.Accepted.Add(act.Act, id);
            var turn = read.State.Turn!;
            var held = turn with { Pending = turn.Pending.Add(act.Act, id) };
            read = read with { State = read.State with { Turn = held }, Lines = [] };
        }
        base.Apply(read);
        if (stale != null && !read.State.Interrupts.Contains(stale)) receipt.TrySetResult();
    }

    protected override void Decide(ActId act, bool allow, string? reason)
    {
        if (state.Turn is not { } turn || !turn.Pending.TryGetValue(act, out var id)) return;
        state = state with { Turn = turn with { Pending = turn.Pending.Remove(act) } };
        Send(Codec.Decision(id, allow));
    }

    public async Task StaleInterrupt(int turn, CancellationToken ct)
    {
        await Call(ct, () =>
        {
            if (state.Turn?.Number != turn || previous?.Turn is not { Id: { } completed } old || !state.EndedTurns.Contains(completed)) return;
            // Generate the actual interrupt for the preceding turn. Carry only its outstanding reply into the live state.
            var stop = Codec.Interrupt(previous, old.Number);
            stale = JsonElement.Parse(stop.Lines.Single()).GetProperty("id").GetString()!;
            Apply(stop with { State = state with { Interrupts = state.Interrupts.Add(stale) } });
        });
        if (stale != null) await receipt.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
    }
}
