using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

sealed class CodexRun(Launch launch, IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock)
    : StreamRun(sink, machine, program, clock, launch.ResumeThread != null)
{
    Protocol state = null!;

    protected override void Initialize() => Apply(Codec.Open(launch, Tree));
    protected override void Turn(int turn, Entry input) => Apply(Codec.Turn(state, turn, input, Guid.NewGuid().ToString()));
    protected override void Say(int turn, Entry message) => Apply(Codec.Say(state, turn, message, Guid.NewGuid().ToString()));
    protected override void Result(ActId act, ActEnd end, string text) => Apply(Codec.Result(state, act, end, text));
    // Codex takes no reason with a refusal.
    protected override void Decide(ActId act, bool allow, string? reason) => Apply(Codec.Decide(state, act, allow));
    protected override void Interrupt(int? turn) => Apply(Codec.Interrupt(state, turn));

    protected override void SetEffort(string? effort) =>
        MoveEffort(state.Set!.Effort, effort ?? (state.Usual is { Length: > 0 } usual ? usual : null), level => (level ?? "") == (effort ?? state.Usual));

    protected override void PutEffort(string? level)
    {
        if (level is null && Returning) Close("Codex cannot be put back to an effort it did not name");
        else Apply(Codec.PutEffort(state, level));
    }

    protected override void Drain(string line)
    {
        if (!state.Steering.IsEmpty) Apply(Codec.Read(state, line, draining: true));
    }

    protected override void Read(string? line, string loss)
    {
        var read = Codec.Read(state, line);
        Apply(read);
        if (read.EndOfStream || read.Refusal != null) Lost(read.Refusal ?? loss);
        if (read.Unsuited is { } why) Unsuited(why);
        if (read.Starting && !AskAgain(() => Apply(Codec.AskServers(state)))) Apply(Codec.Opened(state));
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
        foreach (var line in read.Lines) Send(line);
        foreach (var report in read.Reports) Publish(report);
        if (read.Effort is { } answer) EffortAnswered(answer);
    }
}
