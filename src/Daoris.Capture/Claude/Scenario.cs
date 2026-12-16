using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

using Daoris.Driver.Claude;

namespace Daoris.Captures.Claude;

sealed record Step(int Number, string Tool, string Prompt, string? Target = null, bool Allow = false)
    : ProbeStep(Number, Tool, Prompt, Target, Allow)
{
    public (string Id, string Tool, int Line, bool Held)? Permission { get; set; }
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
    : Probe(number, folder, model, hold, files)
{
    protected override IDriver Driver => new ClaudeDriver(home, [], TimeProvider.System);
    protected override string[] Targets => Step.Files;
    protected override Task Confirmed(IRun run, ProbeStep step, CancellationToken ct) =>
        step.Tool == "interrupt" ? run.Interrupt(step.Number, ct) : Task.CompletedTask;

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

    public override bool Withhold(string line)
    {
        if (Incoming < 0 || JsonNode.Parse(line)?["response"] is not JsonObject reply
            || reply["response"]?["behavior"]?.ToString() != "allow") return false;
        var ask = Frame.Of([lines[Incoming]]).SingleOrDefault();
        if (ask?.Request?["subtype"]?.ToString() != "can_use_tool" || !JsonNode.DeepEquals(ask.Body["request_id"], reply["request_id"])
            || ask.Request["tool_name"]?.ToString() == "mcp__daoris__hand_back") return false;
        Automatic = line;
        return true;
    }

    protected override bool? MatchesRequest(Trial trial, ActId id, int source, string? answer)
    {
        if (source < 0 || Frame.Of([lines[source]]).SingleOrDefault()?.Request is not { } request
            || request["subtype"]?.ToString() != "can_use_tool" || request["tool_use_id"]?.ToString() != id.Id) return null;
        var step = (Step)trial.Step;
        step.Permission ??= (id.Id, request["tool_name"]!.ToString(), source, answer == null);
        return step.AskFor(id.Id) == source;
    }

    protected override string Decline(string answer)
    {
        var frame = JsonNode.Parse(answer)!;
        frame["response"]!["response"] = new JsonObject { ["behavior"] = "deny", ["message"] = Step.Reason };
        return frame.ToJsonString();
    }
}
