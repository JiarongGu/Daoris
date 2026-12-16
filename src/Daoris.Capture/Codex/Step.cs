using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Report;

namespace Daoris.Captures.Codex;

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
            { Steer = new(8, Runtime.Entry.Message, "Stop counting and reply only amber.", From: RuntimeProtocol.Person) },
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

    public static string PathKey(string path)
    {
        var key = path.Replace('\\', '/').TrimEnd('/');
        if (key.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) return "//" + key[8..];
        return key.StartsWith("//?/", StringComparison.Ordinal) ? key[4..] : key;
    }

    public static bool SameFolder(string actual, string expected) =>
        StringComparer.OrdinalIgnoreCase.Equals(PathKey(actual), PathKey(expected));

    bool Shell(JsonObject? item, string folder) => item?["type"]?.ToString() == "commandExecution"
        && item["cwd"]?.ToString() is { } cwd && SameFolder(cwd, folder) && Command(item["command"]?.ToString());

    public bool Completion(JsonObject item, string folder) => Tool == "patch"
        ? item["type"]?.ToString() == "fileChange" && Patch(item["changes"], folder) : Shell(item, folder);

    // Live, check through the ask. On replay include output during the hold, up to the answer.
    public (Rpc? Start, Rpc? Done, Rpc? Output, bool Valid) Match(Rpc[] rows, string? turn, Rpc? ask, ActId? act,
        string folder, int? before)
    {
        var kind = Tool == "patch" ? "fileChange" : "commandExecution";
        var start = rows.FirstOrDefault(f => !f.Sent && f.Turn == turn && f.Method == "item/started" && f.Item?["type"]?.ToString() == kind);
        var id = start?.Item?["id"]?.ToString();
        var done = rows.FirstOrDefault(f => !f.Sent && f.Turn == turn && f.Method == "item/completed" && f.Item?["id"]?.ToString() == id);
        var output = rows.FirstOrDefault(f => !f.Sent && f.Turn == turn && f.Method == $"item/{kind}/outputDelta"
            && f.Params?["itemId"]?.ToString() == id && f.Line < before);
        // The codec proposes the latest patch, including patchUpdated, so only the shell input must match at start.
        var valid = id != null && act?.Id == "item:" + id && (Tool == "patch" || Shell(start!.Item, folder))
            && (ask == null || ask.Method == $"item/{kind}/requestApproval" && ask.Turn == turn && start!.Line < ask.Line
                && ask.Params?["itemId"]?.ToString() == id && Approval(ask.Params, folder));
        return (start, done, output, valid);
    }

    public static readonly string[] ScopeFields = ["additionalPermissions", "networkApprovalContext", "grantRoot"];

    public bool Approval(JsonObject? ask, string folder) => ask != null
        && (!ask.ContainsKey("kind") || Tool != "patch" && ask["kind"]?.ToString() == "command")
        && ScopeFields.All(name => ask[name] == null)
        && (ask["cwd"] is not { } cwd || SameFolder(cwd.ToString(), folder));

    public static string? Denial(string output, string folder)
    {
        // PowerShell can append a generic exception name even when the denied path was unrelated.
        const string prefix = "Access to the path ";
        if (output.Contains(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = Cold.Single(s => s.Tool == "sandbox").Target!;
            var path = PathKey(folder) + "/" + name;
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
