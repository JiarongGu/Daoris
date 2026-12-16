using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

class CodexRun(Launch launch, IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock, IStreamCapture? capture = null)
    : StreamRun(sink, machine, program, clock, launch.ResumeThread != null, capture)
{
    protected Protocol state = null!;

    protected override void Initialize() => Apply(Codec.Open(launch, Tree));
    protected override void Turn(int turn, Entry input) => Apply(Codec.Turn(state, turn, input, Guid.NewGuid().ToString()));
    protected override void Say(int turn, Entry message) => Apply(Codec.Say(state, turn, message, Guid.NewGuid().ToString()));
    protected override void Result(ActId act, ActEnd end, string text) => Apply(Codec.Result(state, act, end, text));
    protected override void Decide(ActId act, bool allow, string? reason) { } // Only doors are decided, by Result.
    protected override void Interrupt(int? turn) => Apply(Codec.Interrupt(state, turn));

    protected override void Drain(string line)
    {
        if (!state.Steering.IsEmpty) Apply(Codec.Read(state, line, draining: true));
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

    protected virtual void Apply(Reading read)
    {
        state = read.State;
        foreach (var line in read.Lines) Send(line);
        foreach (var report in read.Reports) Publish(report);
    }
}
