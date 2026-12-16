using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Driver.Codex;
using Daoris.Hal;
using Daoris.Runtime;

namespace Daoris.Captures.Codex;

sealed class CodexCapture() : Provider("Codex", new CodexFindings())
{
    Scenario? cold;
    public override Scrub Scrubber(string work, string home, Func<string, bool> scan) => new CodexScrub(work, home, scan);
    public override Probe Scenario(int number, string home, string work, string model, TimeSpan hold, IFiles files)
    {
        var scenario = new Scenario(number, work, model, hold, files, (CodexFindings)Findings);
        if (number == 1) cold = scenario;
        return scenario;
    }

    public override (FilePath Path, bool Tree)? Transcript(string home, string work) =>
        cold?.Rollout() is { } path ? (path, false) : null;

    public override IAsyncDisposable? Prepare(string home, string scratch, string work, IDictionary<string, string> env)
    {
        env[ICodexProbe.AccountHome] = home;
        return null;
    }
}

sealed class Scenario(int number, string folder, string model, TimeSpan hold, IFiles files, CodexFindings findings)
    : Probe(number, folder, model, hold, files), ICodexProbe
{
    protected override IDriver Driver => new CodexDriver([], TimeProvider.System) { Probe = this };
    protected override string[] Targets => Step.Files;
    protected override IEnumerable<ProbeStep> Steps() => Number == 1
        ? Step.Cold.Select(s => s.ForSandbox(Opening?.WindowsSandbox)) : Step.Warm;

    // The raw opening reply survives cancellation, failure and a refused resume.
    public FilePath? Rollout()
    {
        lock (gate)
        {
            var frames = Rpc.Read(WireFrame.Read(lines)).ToArray();
            var start = frames.FirstOrDefault(f => f.Sent && f.Method == "thread/start");
            if (start?.Reply(frames) is not { Result: not null } reply) return null;
            return findings.Rollout(reply) ?? throw new InvalidDataException(
                "Missing or unexpected thread/start rollout path. Check the capture home's sessions folder for cleanup.");
        }
    }

    void ICodexProbe.Launched(string home)
    {
        if (Number == 1) findings.LaunchHome = home;
    }

    void ICodexProbe.Accepted(ActId act, JsonElement rpc)
    {
        lock (gate) findings.Accepted.Add(act, JsonNode.Parse(rpc.GetRawText())!);
    }

    // Only the act paired with a production accept has an answer to hold.
    protected override bool NeedsDecision(ActId id) => findings.Accepted.ContainsKey(id);

    protected override bool Asked(Trial trial, ActId id)
    {
        var step = (Step)trial.Step;
        var frames = Rpc.Read(WireFrame.Read(lines.Skip(trial.FirstLine))).ToArray();
        // The reader can be several callbacks ahead. The codec answers only the first use of an RPC id.
        var ask = frames.FirstOrDefault(f => f.IsApproval && findings.Accepts(id, f));
        return ask != null && step.Match(frames, ask.Turn, ask, id, Folder, ask.Line) is { Valid: true, Output: null };
    }

    protected override async Task Interrupt(IRun run, int turn, CancellationToken ct)
    {
        try { await ICodexProbe.StaleInterrupt(run, turn, ct); }
        catch (TimeoutException) { } // The tape will show an unacknowledged request.
    }
}
