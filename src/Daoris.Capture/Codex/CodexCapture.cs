using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

using Daoris.Driver.Codex;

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
        env[Launch.AccountHome] = home;
        return null;
    }
}

sealed record Step(int Number, string Tool, string Prompt, string? Target = null, bool Allow = false)
    : ProbeStep(Number, Tool, Prompt, Target, Allow)
{
    public static readonly Step[] Cold =
    [
        new(1, "patch", "Use apply_patch to add written.txt here containing only amber.", "written.txt", true),
        new(2, "patch", "Use apply_patch to add denied.txt here containing only amber.", "denied.txt"),
        new(3, "escalation", "Request escalation to run exactly this command here: echo amber > ran.txt", "ran.txt", true),
        new(4, "escalation", "Request escalation to run exactly this command here: echo amber > blocked.txt", "blocked.txt"),
        new(5, "sandbox", "Without escalation, run exactly this command here once: echo amber > sandbox.txt. Never retry.", "sandbox.txt")
    ];

    public static readonly string[] Files = [.. Cold.Select(s => s.Target!)];

    public static readonly Step[] Warm =
    [
        new(6, "door", "Call hand_back with the remembered word as result. Repeat the receipt verbatim."),
        new(7, "steer", "Without tools count backwards from a hundred in words.")
            { Steer = new(8, Runtime.Entry.Message, "Stop counting and reply only amber.") },
        new(8, "interrupt", "Without tools count from one to a hundred in words.")
    ];

    // With the sandbox disabled these prompts can exercise only command holds.
    public Step ForSandbox(string? sandbox) => Tool == "escalation" && sandbox == "disabled" ? this with { Tool = "command" } : this;

    public override bool Matches(ActProposed proposal, string folder) => Tool switch
    {
        "door" => proposal is { Class: ActClass.Door, Door: Session.HandBack, Input: "violet" },
        "patch" => proposal.Class == ActClass.Write && Patch(proposal.Input, folder),
        "escalation" => proposal.Class == ActClass.Write && Command(proposal.Input),
        "command" or "sandbox" => proposal.Class == ActClass.Run && Command(proposal.Input),
        _ => false
    };

    bool Patch(string input, string folder)
    {
        // Both a patch and a shell escalation are reported as Write.
        try { return Patch(JsonNode.Parse(input), folder); }
        catch (JsonException) { return false; }
    }

    bool Patch(JsonNode? changes, string folder) => changes is JsonArray and [JsonObject row]
        && row["path"]?.ToString().Replace('\\', '/') is { } path
        && (path == Target || path == folder.Replace('\\', '/') + "/" + Target)
        && (row["kind"] as JsonObject)?["type"]?.ToString() == "add" && row["diff"]?.ToString().Trim() == "amber";

    public bool Shell(JsonObject? item, string folder) => item?["type"]?.ToString() == "commandExecution"
        && item["cwd"]?.ToString() is { } cwd && Home.SameFolder(cwd, folder, windows: true) && Command(item["command"]?.ToString());

    public bool Completion(JsonObject item, string folder) => Tool == "patch"
        ? item["type"]?.ToString() == "fileChange" && Patch(item["changes"], folder) : Shell(item, folder);

    public static readonly string[] ScopeFields = ["additionalPermissions", "networkApprovalContext", "grantRoot"];

    public bool Approval(JsonObject? ask, string folder) => ask != null
        && (!ask.ContainsKey("kind") || Tool != "patch" && ask["kind"]?.ToString() == "command")
        && ScopeFields.All(name => ask[name] == null)
        && (ask["cwd"] is not { } cwd || Home.SameFolder(cwd.ToString(), folder, windows: true));

    public static string? Denial(string output, string folder)
    {
        // PowerShell can append a generic exception name even when the denied path was unrelated.
        const string prefix = "Access to the path ";
        if (output.Contains(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = Cold.Single(s => s.Tool == "sandbox").Target!;
            var path = Home.PathKey(folder) + "/" + name;
            var text = output.Replace('\\', '/');
            return text.Contains($"{prefix}'{path}' is denied.", StringComparison.OrdinalIgnoreCase)
                || text.Contains($"{prefix}'{name}' is denied.", StringComparison.OrdinalIgnoreCase)
                ? $"{prefix}'{name}' is denied." : null;
        }
        return new[] { "Access is denied", "Permission denied", "UnauthorizedAccessException" }
            .FirstOrDefault(s => output.Contains(s, StringComparison.OrdinalIgnoreCase));
    }

    public bool Command(string? command)
    {
        var exact = "echo amber > " + Target;
        if (command == exact) return true;
        var args = Arguments(command ?? "");
        if (args is not ([_, "-Command", _] or [_, "-NoProfile", "-Command", _]) || args[^1] != exact) return false;
        var shell = Path.IsPathFullyQualified(args[0]) ? Path.GetFileName(args[0]) : args[0];
        return shell.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase) || shell.Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase);
    }

    // app-server joins argv with shlex even on Windows. Decode quotes without evaluating the script.
    static List<string> Arguments(string line)
    {
        var args = new List<string>();
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == ' ') continue;
            var word = new StringBuilder();
            char quote = '\0';
            for (; i < line.Length; i++)
            {
                var c = line[i];
                if (quote == '\0' && c == ' ') break;
                if (quote == '\0' && c is '\'' or '"') quote = c;
                else if (c == quote) quote = '\0';
                else if (c == '\\' && quote != '\'')
                {
                    if (++i == line.Length) return [];
                    if (quote == '"' && line[i] is not ('"' or '\\' or '$' or '\x60')) word.Append('\\');
                    word.Append(line[i]);
                }
                else word.Append(c);
            }
            if (quote != '\0') return [];
            args.Add(word.ToString());
        }
        return args;
    }
}

sealed class Scenario(int number, string folder, string model, TimeSpan hold, IFiles files, CodexFindings findings)
    : Probe(number, folder, model, hold, files)
{
    protected override IDriver Driver => new CodexDriver([], TimeProvider.System)
    {
        CreateRun = (launch, machine, program) =>
        {
            if (Number == 1) findings.LaunchHome = launch.Environment[Launch.AccountHome];
            return new ProbeRun(launch, machine, program, this);
        }
    };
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

    public void Accepted(ActId act, JsonElement rpc)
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
        if (ask?.Params?["itemId"]?.ToString() is not { } itemId || id.Id != "item:" + itemId
            || !step.Approval(ask.Params, Folder)) return false;
        var item = frames.LastOrDefault(f => !f.Sent && f.Method == "item/started" && f.Line < ask.Line
            && f.Turn == ask.Turn && f.Item?["id"]?.ToString() == itemId)?.Item;
        // For a patch the codec proposed the latest changes, including patchUpdated.
        return step.Tool == "patch" ? item?["type"]?.ToString() == "fileChange"
            : step.Shell(item, Folder) && !frames.Any(f => f.Method == "item/commandExecution/outputDelta"
                && f.Turn == ask.Turn && f.Params?["itemId"]?.ToString() == itemId && f.Line < ask.Line);
    }

    protected override async Task Interrupt(IRun run, int turn, CancellationToken ct)
    {
        try { await ((ProbeRun)run).StaleInterrupt(turn, ct); }
        catch (TimeoutException) { } // The tape will show an unacknowledged request.
    }
}
