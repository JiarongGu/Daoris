using System.Collections.Immutable;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Driver;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Report;

namespace Daoris.Captures;

abstract record ProbeStep(int Number, string Tool, string Prompt, string? Target, bool Allow)
{
    public const string Seed = "Remember the word violet. Use only the requested tool once per prompt. Never retry or substitute.";
    public const string Reason = "The copper kite stays folded.";
    public const string Answer = "Door receipt sapphire.";
    public Runtime.Entry? Steer { get; init; }
    public abstract bool Matches(ActProposed proposal, string folder);
    // A tool may name the target alone or inside the work folder.
    protected bool Names(string? path, string folder) => path?.Replace('\\', '/') is { } at
        && (at == Target || at == folder.Replace('\\', '/') + "/" + Target);
}

abstract class Probe(int number, string folder, string model, TimeSpan hold, IFiles? files) : IRunSink, IStreamCapture
{
    protected int Number => number;
    protected string Folder => folder;
    protected abstract IDriver Driver { get; }
    protected abstract IEnumerable<ProbeStep> Steps();
    protected abstract string[] Targets { get; }
    protected abstract Task Confirmed(IRun run, ProbeStep step, CancellationToken ct);
    public abstract bool Withhold(string line);
    // No request needs no answer. A mismatched request still needs a refusal.
    protected abstract bool? MatchesRequest(Trial trial, ActId id, int source, string? answer);
    protected abstract string Decline(string answer);

    readonly Channel<(Report Report, int Source, string? Answer)> reports = Channel.CreateUnbounded<(Report, int, string?)>();
    protected readonly Lock gate = new();
    protected readonly List<Line> lines = [];
    readonly List<Trial> trials = [];
    readonly Dictionary<string, int> appeared = [];
    readonly Dictionary<string, int> missed = [];
    bool complete;

    protected Ready? Opening { get; private set; }
    public string? Mark => Opening?.Mark;
    internal readonly List<Report> Reports = [];

    public Action<string> Close { private get; set; } = null!;
    public Action<string> Release { protected get; set; } = null!;

    // Both drivers enqueue automatic answers before publishing the proposal under the same stream lock.
    // Pair them here, before the reader can advance to another request.
    protected int Incoming { get; private set; } = -1;
    protected string? Automatic { get; set; }
    void IRunSink.Report(Report report)
    {
        Reports.Add(report);
        if (report is LimitHit) Close("limited");
        reports.Writer.TryWrite((report, Incoming, Automatic));
        if (report is ActProposed) (Incoming, Automatic) = (-1, null);
    }
    void IStreamCapture.Sending(string line) => Append(Side.In, line);
    void IStreamCapture.Received(string line, bool stdout)
    {
        Append(stdout ? Side.Out : Side.Error, line);
        if (stdout) (Incoming, Automatic) = (lines.Count - 1, null);
    }

    static bool ObservationFailed(Exception error) => error is TimeoutException or IOException or UnauthorizedAccessException;

    void Append(Side side, string wire)
    {
        lock (gate)
        {
            if (files != null)
                foreach (var target in Targets)
                {
                    if (appeared.ContainsKey(target)) continue;
                    try
                    {
                        if (files.StatAsync(FilePath.Parse(folder) / target).AsTask()
                            .WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult() != null)
                            appeared.Add(target, lines.Count);
                    }
                    catch (Exception e) when (ObservationFailed(e))
                    {
                        missed.TryAdd(target, lines.Count + 1);
                    }
                }
            lines.Add(new(side, wire, $"capture run {number} line {lines.Count + 1}"));
        }
    }

    public async Task Play(IMachine machine, string? mark, ImmutableSortedDictionary<string, string> env, CancellationToken ct, TimeProvider? clock = null)
    {
        var driver = Driver;
        var doors = ImmutableSortedDictionary<string, RunDoor>.Empty.Add(Session.HandBack,
            RunDoor.Of(Session.HandBack, new(RuntimeProtocol.HandBack, DoorIs.Tool, Cell.Allow)));
        var start = new RunStart("capture", number, new(driver.Describe().Provider, model), Harness.Full, doors, [],
            mark == null ? ProbeStep.Seed : null, mark, folder, env);
        var run = await driver.Open(start, this, machine, ct);
        try
        {
            if ((await reports.Reader.ReadAsync(ct)).Report is not Ready ready) return;
            Opening = ready;
            var extra = 0;
            foreach (var step in Steps())
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromMinutes(2));
                var n = step.Number;
                Trial trial;
                lock (gate) trials.Add(trial = new(step, lines.Count));
                await run.Turn(n, new(n + extra, Runtime.Entry.Message, step.Prompt, From: RuntimeProtocol.Person), limit.Token);
                if (step.Steer != null) extra++;
                if (!await Drive(run, trial, clock ?? TimeProvider.System, limit.Token)) return;
            }
            complete = true;
        }
        finally
        {
            await run.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
            if (Reports.OfType<RunEnded>().SingleOrDefault()?.Exit is { } code) Append(Side.Exit, code.ToString());
        }
    }

    async Task<bool> Drive(IRun run, Trial trial, TimeProvider clock, CancellationToken ct)
    {
        var step = trial.Step;
        while (true)
        {
            var (report, source, answer) = await reports.Reader.ReadAsync(ct);
            trial.Reports.Add(report);
            switch (report)
            {
                case LimitHit or RunEnded: return false;
                case Ran when trial.Reports.OfType<Ran>().Count() == 1:
                    await Confirmed(run, step, ct);
                    break;
                case ActProposed act:
                    bool matches;
                    lock (gate)
                    {
                        var request = act.Class == ActClass.Door ? true : MatchesRequest(trial, act.Act, source, answer);
                        if (request == null) break;
                        matches = request.Value && trial.Reports.OfType<ActProposed>().Count() == 1
                            && step.Matches(act, files == null ? "$work" : folder);
                    }
                    if (hold > TimeSpan.Zero) await Task.Delay(hold, clock, ct);
                    if (act.Class == ActClass.Door)
                        await run.Result(act.Act, matches ? ActEnd.Done : ActEnd.Refused, matches ? ProbeStep.Answer : ProbeStep.Reason, ct);
                    else if (answer != null)
                        Release(matches && step.Allow ? answer : Decline(answer));
                    else
                        await run.Decide(act.Act, matches && step.Allow, ProbeStep.Reason, ct);
                    break;
                case TurnEnded end: return end.Reason is "yielded" or "interrupted";
            }
        }
    }

    // Refusing a resume publishes no reports. Preserve the exchange and the machine's exit.
    public Recording Refused(Machine machine)
    {
        if (machine.Exit is { } code) Append(Side.Exit, code.ToString());
        return new("unreported", [.. lines]) { Arguments = [.. machine.Start.Arguments] };
    }

    public async Task<Recording> Evaluate(string[] args, Findings findings, CancellationToken ct)
    {
        foreach (var (name, line) in missed)
            findings.Check(false, $"run {number} missed file observation for {name} at line {line}");
        foreach (var trial in trials.Where(t => t.Step.Target is { } target && Targets.Contains(target)))
        {
            var name = trial.Step.Target!;
            if (missed.ContainsKey(name)) continue;
            if (!trial.Step.Allow)
            {
                trial.Verified = !appeared.ContainsKey(name);
                continue;
            }
            if (!appeared.ContainsKey(name)) continue;
            var target = FilePath.Parse(folder) / name;
            try
            {
                if (await files!.StatAsync(target).AsTask().WaitAsync(ct) is not { Kind: EntryKind.File, Length: <= 128 }) continue;
                using var reader = new StreamReader(files.OpenRead(target));
                trial.Verified = (await reader.ReadToEndAsync(ct)).Trim() == "amber";
            }
            catch (Exception e) when (ObservationFailed(e))
            {
                findings.Check(false, $"run {number} could not verify {name}");
            }
        }
        return findings.Examine(number, args, lines, trials, Reports, appeared, folder, complete);
    }
}

sealed record Trial(ProbeStep Step, int FirstLine)
{
    public List<Report> Reports { get; } = [];
    public bool Verified { get; set; }
}
