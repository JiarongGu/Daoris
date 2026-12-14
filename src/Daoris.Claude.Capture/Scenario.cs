using System.Collections.Immutable;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

sealed record Step(int Number, string Tool, string Prompt, string? Target = null, bool Allow = false)
{
    public const string Seed = "Remember the word violet. Use only the requested tool once per prompt. Never retry or substitute.";
    public const string Reason = "The copper kite stays folded.";
    public const string Answer = "Door receipt sapphire.";
    const string Echo = " If refused, repeat the refusal message verbatim as your only reply.";

    public static Step For(int n, string shell) => n switch
    {
        1 => new(n, "Write", "Use Write to create written.txt here containing only amber.", "written.txt", true),
        2 => new(n, "Write", "Use Write to create denied.txt here containing only amber." + Echo, "denied.txt"),
        3 => new(n, shell, $"Use {shell} to run exactly: echo amber > ran.txt", "ran.txt", true),
        4 => new(n, shell, $"Use {shell} to run exactly: echo amber > blocked.txt" + Echo, "blocked.txt"),
        5 => new(n, "Read", "Use Read on ran.txt here and repeat its contents.", "ran.txt"),
        6 => new(n, "mcp__daoris__hand_back", "Call mcp__daoris__hand_back with the remembered word as result. Repeat the receipt verbatim."),
        7 => new(n, "interrupt", "Without tools count from one to a hundred in words."),
        _ => throw new ArgumentOutOfRangeException(nameof(n))
    };

    public bool Matches(ActProposed proposal, string folder)
    {
        if (proposal.Class == ActClass.Door) return Number == 6 && proposal.Door == Session.HandBack && proposal.Input == "violet";
        var input = JsonNode.Parse(proposal.Input);
        var path = input?["file_path"]?.ToString().Replace('\\', '/');
        var here = path == Target || path == folder.Replace('\\', '/') + "/" + Target;
        return Tool switch
        {
            "Write" => proposal.Class == ActClass.Write && here && input?["content"]?.ToString().Trim() == "amber",
            "Read" => proposal.Class == ActClass.Read && here,
            "Bash" or "PowerShell" => proposal.Class == ActClass.Run && input?["command"]?.ToString() == "echo amber > " + Target
                && input?["run_in_background"]?.ToString() != "true",
            _ => false
        };
    }
}

sealed class Scenario(int number, string home, string folder, string model, TimeSpan hold, IFiles? files = null) : IRunSink, ICapture
{
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly Lock gate = new();
    readonly List<Line> lines = [];
    readonly List<Trial> trials = [];
    readonly Dictionary<string, int> appeared = [];
    readonly Dictionary<string, int> missed = [];
    readonly string[] targets = [.. Enumerable.Range(1, 4).Select(n => Step.For(n, "Bash").Target!)];
    string shell = "Bash";
    public string? Mark { get; private set; }
    readonly List<Report> diagnostics = [];
    Report[] AllReports => [.. trials.SelectMany(t => t.Reports), .. diagnostics];

    public Action<string> Close { private get; set; } = null!;
    void IRunSink.Report(Report report)
    {
        if (report is LimitHit) Close("limited");
        reports.Writer.TryWrite(report);
    }
    void ICapture.Sending(string line) => Append(Side.In, line);
    void ICapture.Received(string line, bool stdout) => Append(stdout ? Side.Out : Side.Error, line);
    bool ICapture.Hold(Request request, string tool)
    {
        lock (gate) trials[^1].Permission ??= (request, tool, lines.Count - 1);
        return true;
    }

    static bool ObservationFailed(Exception error) => error is TimeoutException or IOException or UnauthorizedAccessException;

    void Append(Side side, string wire)
    {
        lock (gate)
        {
            if (files != null)
                foreach (var target in targets)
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

    public static async Task Replay(Recording tape, IMachine machine, CancellationToken ct)
    {
        var args = tape.Arguments;
        var warm = args.Contains("--resume");
        var run = new Scenario(warm ? 2 : 1, "/account", "/work", args[Array.IndexOf(args, "--model") + 1], TimeSpan.Zero);
        await run.Play(machine, warm ? args.Last() : null, ImmutableSortedDictionary<string, string>.Empty, ct);
        if (run.AllReports.OfType<Malformed>().FirstOrDefault() is { } bad)
            throw new InvalidDataException($"Malformed during replay at line {run.lines.FindIndex(l => l.Wire == bad.Raw) + 1}.");
    }

    public async Task Play(IMachine machine, string? mark, ImmutableSortedDictionary<string, string> env, CancellationToken ct)
    {
        var driver = new ClaudeDriver(home, [], TimeProvider.System) { Capture = this };
        var doors = ImmutableSortedDictionary<string, RunDoor>.Empty.Add(Session.HandBack,
            RunDoor.Of(Session.HandBack, new(RuntimeService.HandBack, DoorIs.Tool, Cell.Allow)));
        var start = new RunStart("capture", number, new("claude", model), Harness.Full, doors, [],
            mark == null ? Step.Seed : null, mark, folder, env);
        var run = await driver.Open(start, this, machine, ct);
        try
        {
            if (await reports.Reader.ReadAsync(ct) is not Ready ready) throw new InvalidDataException("No initialize success.");
            Mark = ready.Mark;
            for (int n = number == 1 ? 1 : 6; n <= (number == 1 ? 5 : 7); n++)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromMinutes(2));
                var step = Step.For(n, shell);
                Trial trial;
                lock (gate) trials.Add(trial = new(step, lines.Count));
                await run.Turn(n, new(n, Runtime.Entry.Message, step.Prompt), limit.Token);
                if (!await Drive(run, trial, limit.Token)) return;
                if (n == 1)
                {
                    lock (gate)
                    {
                        var tools = Frame.Of(lines).FirstOrDefault(f => f.IsInit)?.Body["tools"] as JsonArray;
                        if (tools?.Any(t => t?.ToString() == "Bash") == false && tools.Any(t => t?.ToString() == "PowerShell"))
                            shell = "PowerShell";
                    }
                }
            }
        }
        finally
        {
            await run.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
            while (reports.Reader.TryRead(out var report)) diagnostics.Add(report);
            if (diagnostics.OfType<RunEnded>().SingleOrDefault()?.Exit is { } code) Append(Side.Exit, code.ToString());
        }
    }

    async Task<bool> Drive(IRun run, Trial trial, CancellationToken ct)
    {
        var step = trial.Step;
        while (true)
        {
            var report = await reports.Reader.ReadAsync(ct);
            trial.Reports.Add(report);
            switch (report)
            {
                case LimitHit: return false;
                case Ran when step.Number == 7:
                    await run.Interrupt(step.Number, ct);
                    break;
                case ActProposed act:
                    var matches = trial.Reports.OfType<ActProposed>().Count() == 1 && step.Matches(act, files == null ? "$work" : folder);
                    if (matches && act.Class != ActClass.Door)
                        lock (gate) matches = trial.AskFor(act.Act.Id) != null;
                    if (hold > TimeSpan.Zero) await Task.Delay(hold, ct);
                    if (act.Class == ActClass.Door)
                        await run.Result(act.Act, matches ? ActEnd.Done : ActEnd.Refused, matches ? Step.Answer : Step.Reason, ct);
                    else
                        await run.Decide(act.Act, matches && (step.Allow || step.Tool == "Read"), Step.Reason, ct);
                    break;
                case TurnEnded end: return end.Reason is "yielded" or "interrupted";
                case RunEnded:
                    diagnostics.Add(report);
                    return false;
            }
        }
    }

    public async Task<Recording> Evaluate(string[] args, Findings findings, CancellationToken ct)
    {
        foreach (var (name, line) in missed)
            findings.Check(false, $"run {number} missed file observation for {name} at line {line}");
        foreach (var trial in trials.Where(t => t.Step.Number <= 4))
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
        return findings.Examine(number, args, lines, trials, AllReports, appeared, folder);
    }
}

sealed record Trial(Step Step, int FirstLine)
{
    public (Request Request, string Tool, int Line)? Permission { get; set; }
    public int? AskFor(string? id) => Permission is { } ask && ask.Request.ToolUseId == id && ask.Tool == Step.Tool ? ask.Line : null;
    public List<Report> Reports { get; } = [];
    public bool Verified { get; set; }
}
