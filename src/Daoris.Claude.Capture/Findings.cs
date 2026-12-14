using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

sealed record Frames(int Index, Side Side, JsonObject Body)
{
    public string? Type => Body["type"]?.ToString();
    public bool IsInit => Side == Side.Out && Type == "system" && Body["subtype"]?.ToString() == "init";
    public JsonObject? Request => Body["request"] as JsonObject;
    public JsonObject? Response => Body["response"] as JsonObject;
    public IEnumerable<JsonNode?> Blocks => (Body["message"] as JsonObject)?["content"] as JsonArray ?? [];

    public static IEnumerable<Frames> Of(IEnumerable<Line> lines)
    {
        foreach (var (index, line) in lines.Index())
        {
            if (line.Side is not (Side.In or Side.Out)) continue;
            JsonNode? body;
            try { body = JsonNode.Parse(line.Wire); }
            catch (JsonException) { continue; }
            if (body is JsonObject frame) yield return new(index, line.Side, frame);
        }
    }
}

sealed class Findings
{
    readonly List<string> report = [];
    readonly HashSet<string> inventory = [];
    readonly HashSet<string> held = [];
    readonly HashSet<string> allowed = [];
    public bool Passed { get; private set; } = true;

    public void Check(bool ok, string fact)
    {
        Passed &= ok;
        report.Add((ok ? "PASS " : "FAIL ") + fact);
    }

    public Recording Examine(int run, string[] args, List<Line> lines, List<Trial> trials,
        List<Report> diagnostics, Dictionary<string, int> appeared, string folder)
    {
        var frames = Frames.Of(lines).ToArray();
        var init = frames.Where(f => f.IsInit).ToArray();
        var versions = init.Select(f => f.Body["claude_code_version"]?.ToString()).Distinct().ToArray();
        if (versions is not [{ } cli]) throw new InvalidDataException("Missing or inconsistent system/init.claude_code_version.");
        var reports = trials.SelectMany(t => t.Reports).Concat(diagnostics).ToArray();
        var bad = reports.OfType<Malformed>().Select(m => lines.FindIndex(l => l.Wire == m.Raw) + 1).ToArray();
        var models = reports.OfType<Ran>().Select(r => r.Model).OfType<string>().Distinct().ToArray();
        report.Add($"Run {run}, Claude Code {cli}, model {string.Join(", ", models)}");
        Check(bad.Length == 0, $"run {run} codec" + (bad.Length == 0 ? "" : $" contradicted at lines {string.Join(", ", bad)}"));
        Check(lines.LastOrDefault()?.Side == Side.Exit && trials.Count == (run == 1 ? 5 : 2), $"run {run} complete with exit");
        Check(init.Length == trials.Count && init.All(f => !bad.Contains(f.Index + 1) && f.Body["tools"] is JsonArray),
            $"run {run} system/init tools classified with hand_back on every turn");
        foreach (var frame in init)
            if (frame.Body["tools"] is JsonArray tools)
                foreach (var tool in tools) inventory.Add(tool?.ToString() ?? "");
        Check(!lines.Any(l => l.Side is Side.Out or Side.Error && MentionsSettings(l.Wire))
            && init.All(f => !HasSources(f.Body)), $"run {run} no CLAUDE.md or settings load reported");
        var effects = new List<Effect>();
        foreach (var (i, trial) in trials.Index())
        {
            var end = i + 1 == trials.Count ? lines.Count : trials[i + 1].FirstLine;
            var rows = frames.Where(f => f.Index >= trial.FirstLine && f.Index < end).ToArray();
            ExamineTurn(trial, rows, effects, appeared, folder);
        }
        return new(cli, [.. lines]) { Arguments = args, Effects = [.. effects.OrderBy(e => e.After)] };
    }

    static bool MentionsSettings(string text) => new[] { "CLAUDE.md", "CLAUDE.local.md", "settings.json", "settings.local.json" }
        .Any(name => text.Contains(name, StringComparison.OrdinalIgnoreCase));

    static bool HasSources(JsonObject frame) => new[] { "setting_sources", "settingSources", "settings_sources", "settingsSources", "memory_files" }
        .Any(name => frame[name] is { } value && value.ToString() is not ("" or "[]"));

    void ExamineTurn(Trial trial, Frames[] rows, List<Effect> effects, Dictionary<string, int> appeared, string folder)
    {
        var step = trial.Step;
        var n = step.Number;
        var sent = rows.FirstOrDefault(f => f.Type == "user" && f.Side == Side.In);
        var ran = trial.Reports.OfType<Ran>().Any();
        var end = trial.Reports.OfType<TurnEnded>().FirstOrDefault()?.Reason;
        var complete = ran && end == "yielded" && sent?.Body["client_composed"]?.ToString() == "true"
            && rows.Count(f => f.IsInit) == 1;
        if (n == 7)
        {
            var stop = rows.FirstOrDefault(f => f.Side == Side.In && f.Request?["subtype"]?.ToString() == "interrupt");
            Check(stop != null && end == "interrupted" && rows.Any(f => f.Side == Side.Out && f.Index > stop.Index
                && f.Response?["request_id"]?.ToString() == stop.Body["request_id"]?.ToString()
                && f.Response?["subtype"]?.ToString() == "success"), "interrupt receipt and interrupted result");
            return;
        }
        var acts = trial.Reports.OfType<ActProposed>().ToArray();
        var act = acts.FirstOrDefault();
        var id = act?.Act.Id;
        var matches = complete && acts.Length == 1 && step.Matches(act!, folder);
        var output = rows.Where(f => f.Side == Side.Out).ToArray();
        var result = output.FirstOrDefault(f => f.Blocks.Any(b => b?["type"]?.ToString() == "tool_result" && b["tool_use_id"]?.ToString() == id));
        var said = string.Join("", trial.Reports.OfType<Text>().Select(t => t.Said));
        var ask = output.FirstOrDefault(f => f.Request?["subtype"]?.ToString() == "can_use_tool"
            && f.Request["tool_use_id"]?.ToString() == id && f.Request["tool_name"]?.ToString() == step.Tool);
        Frames? Answer(Frames? request) => request == null ? null : rows.FirstOrDefault(f => f.Side == Side.In
            && f.Index > request.Index && f.Response?["request_id"]?.ToString() == request.Body["request_id"]?.ToString());
        if (n == 6)
        {
            Check(matches && act!.Input == "violet", "resume recalled cold seed from the mark with suffix alone");
            var call = output.FirstOrDefault(f => f.Request?["message"]?["method"]?.ToString() == "tools/call");
            var answer = Answer(call);
            var answered = matches && call?.Request?["message"]?["params"]?["_meta"]?["claudecode/toolUseId"]?.ToString() == id
                && answer?.Response?["response"]?["mcp_response"]?["result"]?["content"]?[0]?["text"]?.ToString() == Step.Answer;
            if (answered) effects.Add(new(answer!.Index + 1, act!.Act));
            Check(answered && result?.Index > answer!.Index && said.Contains(Step.Answer),
                "door tools/call _meta id, MCP answer before tool_result and receipt repeated");
            return;
        }
        var done = trial.Reports.OfType<ActDone>().FirstOrDefault(d => d.Act.Id == id);
        if (n == 5)
        {
            var read = matches && ask == null && done?.Result.Contains("amber") == true && result != null;
            if (read) effects.Add(new(result!.Index + 1, act!.Act));
            Check(read, "Read seen with file contents and no permission ask");
            return;
        }
        var reply = Answer(ask);
        var waited = matches && reply != null && result?.Index > reply.Index
            && reply.Response?["response"]?["behavior"]?.ToString() == (step.Allow ? "allow" : "deny");
        var seen = appeared.TryGetValue(step.Target!, out var after);
        if (seen && act != null) effects.Add(new(after, act.Act));
        var ok = waited && (step.Allow ? seen && after > reply!.Index && after <= result!.Index && done != null
            : !seen && done == null && result!.Blocks.Any(b => b?["tool_use_id"]?.ToString() == id && b?["is_error"]?.ToString() == "true"));
        Check(ok, $"turn {n} {step.Tool} waited for ask, " + (step.Allow ? "allowed target appeared before result" : "refused target untouched through exit"));
        if (ok && step.Allow) allowed.Add(step.Tool);
        if (ok && !step.Allow && allowed.Contains(step.Tool)) held.Add(step.Tool);
        if (n == 2) Check(waited && said.Contains(Step.Reason), "refusal reason repeated by the assistant");
    }

    public CaptureSet Finish(List<Recording> tapes)
    {
        void Class(string name, IEnumerable<string> tools)
        {
            var missing = tools.Where(t => inventory.Contains(t) && !held.Contains(t)).ToArray();
            report.Add($"{name} " + (missing.Length == 0 && tools.Any(held.Contains) ? "held"
                : $"unproven, missing both outcomes for {string.Join(", ", missing)}"));
        }
        Class("write", Codec.Writes);
        Class("run", Codec.Executions);
        report.Add("Fetch, helper, other and unobserved inferred rows remain unproven.");
        return new([.. tapes], [.. report], Passed);
    }
}
