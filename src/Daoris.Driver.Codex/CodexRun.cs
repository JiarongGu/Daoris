using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

sealed class CodexRun(Launch launch, IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock, IStreamCapture? capture)
    : StreamRun(sink, machine, program, clock, launch.ResumeThread != null, capture)
{
    Protocol state = null!;
    readonly bool probing = capture != null;
    TaskCompletionSource? interruptReply;

    protected override void Initialize()
    {
        var open = Codec.Open(launch, Tree);
        Apply(open with { State = open.State with { HoldApprovals = probing } });
    }
    protected override void Turn(int turn, Entry input) => Apply(Codec.Turn(state, turn, input, Guid.NewGuid().ToString()));
    protected override void Say(int turn, Entry message) => Apply(Codec.Say(state, turn, message, Guid.NewGuid().ToString()));
    protected override void Result(ActId act, ActEnd end, string text) => Apply(Codec.Result(state, act, end, text));
    protected override void Decide(ActId act, bool allow, string? reason) => Apply(Codec.Decide(state, act, allow));
    protected override void Interrupt(int? turn) => Apply(Codec.Interrupt(state, turn));

    // Only capture can deliberately name a completed turn while another is running.
    internal async Task ProbeInterrupt(string completed, CancellationToken ct)
    {
        var reply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Call(ct, () =>
        {
            if (!probing || !state.EndedTurns.Contains(completed) || state.Turn == null) return;
            interruptReply = reply;
            Apply(Codec.ProbeInterrupt(state, completed));
        });
        if (interruptReply != null) await reply.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
    }

    protected override void Read(string? line, string loss)
    {
        var read = Codec.Read(state, line);
        Apply(read);
        if (read.EndOfStream || read.Refusal != null) Lost(read.Refusal ?? loss);
        if (!read.RuleFolders.IsEmpty) OpeningCheck = Task.Run(() => CheckRules(read), Stopping);
    }

    async Task CheckRules(Reading check)
    {
        try
        {
            var files = new Dictionary<string, string[]>();
            foreach (var folder in check.RuleFolders)
            {
                Stopping.ThrowIfCancellationRequested();
                var contents = await Machine.ReadFilesAsync(folder, ".rules", Stopping).ConfigureAwait(false);
                Stopping.ThrowIfCancellationRequested();
                files.Add(folder, [.. contents.Select(bytes => Utf8.GetString(bytes))]);
            }
            // Only the folders and their contents participate in validation. Keep any intervening
            // notifications by applying the verdict to the current protocol under the gate.
            var clear = Home.Clear(check.RuleFolders, files);
            await Call(Stopping, () => Apply(Codec.Rules(state, clear))).ConfigureAwait(false);
        }
        catch (Exception error) { Close(error.Message); }
    }

    void Apply(Reading read)
    {
        state = read.State;
        if (!state.Interrupts.Contains(Codec.ProbeId)) interruptReply?.TrySetResult();
        foreach (var line in read.Lines) Send(line);
        foreach (var report in read.Reports) Publish(report);
    }
}
