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

    public override void Launched(StartSpec start) => ((CodexFindings)Findings).LaunchHome = start.Environment[Launch.AccountHome];

    public override IAsyncDisposable? Prepare(string home, string scratch, string work, IDictionary<string, string> env,
        Func<IEnumerable<string>, IOpenWatch> watch)
    {
        env[Launch.AccountHome] = home;
        return null;
    }
}

sealed class Scenario(int number, string folder, string model, TimeSpan hold, IFiles files, CodexFindings findings)
    : Probe(number, folder, model, hold, files)
{
    string? steer, stale;
    protected override IDriver Driver => new CodexDriver([], TimeProvider.System);
    protected override string[] Targets => Step.Files;
    protected override IEnumerable<ProbeStep> Steps() => Number == 1
        ? Step.Cold.Select(s => s.ForSandbox(Launch.SandboxOf(Opening))) : Step.Warm;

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

    public override bool Withhold(string line)
    {
        var frame = JsonNode.Parse(line)!;
        var method = frame["method"]?.ToString();
        if (method == "turn/steer") steer = line;
        else if (method == "turn/interrupt" && steer != null) stale = line;
        else if (frame["result"]?["decision"]?.ToString() == "accept") Automatic = line;
        else return false;
        return true;
    }

    protected override string Decline(string answer)
    {
        var frame = JsonNode.Parse(answer)!;
        frame["result"]!["decision"] = "decline";
        return frame.ToJsonString();
    }

    protected override bool? MatchesRequest(Trial trial, ActId id, int source, string? answer)
    {
        if (answer == null) return null;
        findings.Accepted.Add(id, JsonNode.Parse(answer)!["id"]!);
        var step = (Step)trial.Step;
        var frames = Rpc.Read(WireFrame.Read(lines.Skip(trial.FirstLine).Take(source - trial.FirstLine + 1))).ToArray();
        return frames.LastOrDefault() is { IsApproval: true } ask && findings.Accepts(id, ask)
            && step.Match(frames, ask.Turn, ask, id, Folder, ask.Line) is { Valid: true, Output: null };
    }

    protected override async Task Confirmed(IRun run, ProbeStep step, CancellationToken ct)
    {
        if (step.Steer is { } message)
        {
            await run.Say(step.Number, message, ct);
            if (steer == null) return;
            // Register the interrupt before the server can finish in response to the steer.
            await run.Interrupt(step.Number, ct);
            Release(steer);
            steer = null;
        }
        else if (step.Tool == "interrupt" && stale != null) Release(stale);
    }
}
