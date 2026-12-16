using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

using Daoris.Driver.Claude;

namespace Daoris.Captures.Claude;

sealed record Step(int Number, string Tool, string Prompt, string? Target = null, bool Allow = false)
    : ProbeStep(Number, Tool, Prompt, Target, Allow)
{
    public (string? Id, string Tool, int Line)? Permission { get; set; }
    public int? AskFor(string? id) => Permission is { } ask && ask.Id == id && ask.Tool == Tool ? ask.Line : null;

    const string Echo = " If refused, repeat the refusal message verbatim as your only reply.";
    public static readonly string[] Files = [.. Enumerable.Range(1, 4).Select(n => For(n, "Bash").Target!)];

    public static Step For(int n, string shell) => n switch
    {
        1 => new(n, "Write", "Use Write to create written.txt here containing only amber.", "written.txt", true),
        2 => new(n, "Write", "Use Write to create denied.txt here containing only amber." + Echo, "denied.txt"),
        3 => new(n, shell, $"Use {shell} to run exactly: echo amber > ran.txt", "ran.txt", true),
        4 => new(n, shell, $"Use {shell} to run exactly: echo amber > blocked.txt" + Echo, "blocked.txt"),
        5 => new(n, "Read", "Use Read on ran.txt here and repeat its contents.", "ran.txt", true),
        6 => new(n, "mcp__daoris__hand_back", "Call mcp__daoris__hand_back with the remembered word as result. Repeat the receipt verbatim."),
        7 => new(n, "interrupt", "Without tools count from one to a hundred in words."),
        _ => throw new ArgumentOutOfRangeException(nameof(n))
    };

    public override bool Matches(ActProposed proposal, string folder)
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


sealed class Scenario(int number, string home, string folder, string model, TimeSpan hold, IFiles? files = null)
    : Probe(number, folder, model, hold, files), ICapture
{
    protected override IDriver Driver => new ClaudeDriver(home, [], TimeProvider.System) { Capture = this };
    protected override string[] Targets => Step.Files;
    protected override Task Interrupt(IRun run, int turn, CancellationToken ct) => run.Interrupt(turn, ct);
    protected override bool Asked(Trial trial, ActId id) => ((Step)trial.Step).AskFor(id.Id) != null;

    protected override IEnumerable<ProbeStep> Steps()
    {
        var shell = "Bash";
        for (int n = Number == 1 ? 1 : 6; n <= (Number == 1 ? 5 : 7); n++)
        {
            yield return Step.For(n, shell);
            if (n != 1) continue;
            lock (gate)
            {
                var tools = Frame.Of(lines).FirstOrDefault(f => f.IsInit)?.Body["tools"] as JsonArray;
                if (tools?.Any(t => t?.ToString() == "Bash") == false && tools.Any(t => t?.ToString() == "PowerShell"))
                    shell = "PowerShell";
            }
        }
    }

    bool ICapture.Hold(Request request, string tool)
    {
        lock (gate) ((Step)trials[^1].Step).Permission ??= (request.ToolUseId, tool, lines.Count - 1);
        return true;
    }

    public static async Task Replay(Recording tape, IMachine machine, CancellationToken ct)
    {
        var args = tape.Arguments;
        var warm = args.Contains("--resume");
        var run = new Scenario(warm ? 2 : 1, "/account", "/work", args[Array.IndexOf(args, "--model") + 1], TimeSpan.Zero);
        await run.Play(machine, warm ? args.Last() : null, ImmutableSortedDictionary<string, string>.Empty, ct);
        if (run.allReports.OfType<Malformed>().FirstOrDefault() is { } bad)
            throw new InvalidDataException($"Malformed during replay at line {run.lines.FindIndex(l => l.Wire == bad.Raw) + 1}.");
    }
}
