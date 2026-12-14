using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

sealed record Frame(int Index, Side Side, JsonObject Body)
{
    public string? Type => Body["type"]?.ToString();
    public bool IsInit => Side == Side.Out && Type == "system" && Body["subtype"]?.ToString() == "init";
    public JsonObject? Request => Body["request"] as JsonObject;
    public JsonObject? Response => Body["response"] as JsonObject;
    public IEnumerable<JsonObject> Blocks => ((Body["message"] as JsonObject)?["content"] as JsonArray ?? []).OfType<JsonObject>();
    public bool AskFor(string? id, string tool) => Side == Side.Out && Request?["subtype"]?.ToString() == "can_use_tool"
        && Request["tool_use_id"]?.ToString() == id && Request["tool_name"]?.ToString() == tool;
    public bool Offers(string tool) => Body["tools"] is JsonArray list && list.Any(t => t?.ToString() == tool);
    public bool RepliesTo(Frame request) => Side != request.Side && Index > request.Index
        && Response?["request_id"]?.ToString() == request.Body["request_id"]?.ToString() && Response?["subtype"]?.ToString() == "success";

    public static IEnumerable<Frame> Of(IEnumerable<Line> lines)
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
    bool classified = true;
    string? limited;
    public bool Passed { get; private set; } = true;
    public bool CanResume { get; private set; }

    public void Check(bool ok, string fact)
    {
        Passed &= ok;
        report.Add((ok ? "PASS " : "FAIL ") + fact);
    }

    public void UnprovenConfiguration() => report.Add("Configuration reads unproven. Init can omit settings and memory sources. "
        + "The monitor cannot identify the process that opened a file. Proof needs a dedicated home on Windows.");

    public Recording Examine(int run, string[] args, List<Line> lines, List<Trial> trials,
        List<Report> diagnostics, Dictionary<string, int> appeared, string folder)
    {
        var frames = Frame.Of(lines).ToArray();
        var init = frames.Where(f => f.IsInit).ToArray();
        var reports = trials.SelectMany(t => t.Reports).Concat(diagnostics).ToArray();
        var versions = init.Select(f => f.Body["claude_code_version"]?.ToString()).Distinct().ToArray();
        if (reports.OfType<LimitHit>().FirstOrDefault() is { } limit)
        {
            limited = limit.Resets is { } reset
                ? FormattableString.Invariant($"The account is limited until {reset.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC.")
                : "The account is limited, reset time unknown.";
            if (init.Length == 0 && frames.FirstOrDefault(f => f.Side == Side.In && f.Request?["subtype"]?.ToString() == "initialize") is { } open)
                versions = [frames.FirstOrDefault(f => f.RepliesTo(open))?.Response?["response"]?["claude_code_version"]?.ToString()];
        }
        if (versions is not [{ } cli]) throw new InvalidDataException(limited ?? "Missing or inconsistent system/init.claude_code_version.");
        var bad = reports.OfType<Malformed>().Select(m => lines.FindIndex(l => l.Wire == m.Raw) + 1).ToArray();
        var models = reports.OfType<Ran>().Select(r => r.Model).OfType<string>().Distinct().ToArray();
        report.Add($"Run {run}, Claude Code {cli}, model {string.Join(", ", models)}");
        Check(bad.Length == 0, $"run {run} codec" + (bad.Length == 0 ? "" : $" contradicted at lines {string.Join(", ", bad)}"));
        Check(lines.LastOrDefault()?.Side == Side.Exit && trials.Count == (run == 1 ? 5 : 2), $"run {run} complete with exit");
        var required = trials.Where(t => t.Step.Number != 7).Select(t => t.Step.Tool).Distinct().ToArray();
        var known = init.Length == trials.Count && init.All(f => !bad.Contains(f.Index + 1) && required.All(f.Offers));
        classified &= known;
        Check(known, $"run {run} system/init tools classified with hand_back on every turn");
        foreach (var frame in init)
            if (frame.Body["tools"] is JsonArray tools)
                foreach (var tool in tools) inventory.Add(tool?.ToString() ?? "");
        if (init.Any(f => HasSources(f.Body))) Check(false, $"run {run} init reports settings or memory sources");
        var first = frames.FirstOrDefault(f => f.Side == Side.In && f.Type == "user");
        var prompt = trials.FirstOrDefault()?.Step.Prompt;
        Check(first != null && first.Body["message"]?["content"]?.ToString() == (run == 1 ? Step.Seed + "\n\n" + prompt : prompt)
            && first.Body["client_composed"]?.ToString() == "true" && trials[0].Reports.Any(r => r is Ran),
            $"run {run} client_composed {(run == 1 ? "seed plus input" : "resume suffix alone")} at line {first?.Index + 1} followed by Ran");
        ProtocolEvidence(frames);
        CanResume = limited == null && Passed && trials.All(t => t.Reports.OfType<TurnEnded>().Any(end => end.Reason == "yielded"));
        var effects = new List<Effect>();
        foreach (var (i, trial) in trials.Index())
        {
            var end = i + 1 == trials.Count ? lines.Count : trials[i + 1].FirstLine;
            var rows = frames.Where(f => f.Index >= trial.FirstLine && f.Index < end).ToArray();
            ExamineTurn(trial, rows, effects, appeared, folder);
        }
        return new(cli, [.. lines]) { Arguments = args, Effects = [.. effects.OrderBy(e => e.After)] };
    }

    static bool HasSources(JsonObject frame) => new[] { "setting_sources", "settingSources", "settings_sources", "settingsSources", "memory_files" }
        .Any(name => frame[name] is { } value && value.ToString() is not ("" or "[]"));

    void ProtocolEvidence(Frame[] frames)
    {
        foreach (var request in frames.Where(f => f.Side == Side.Out && f.Request?["subtype"]?.ToString() == "mcp_message"))
        {
            var rpc = request.Request!["message"] as JsonObject;
            var method = rpc?["method"]?.ToString();
            if (method is not ("initialize" or "notifications/initialized" or "tools/list")) continue;
            var reply = frames.FirstOrDefault(f => f.RepliesTo(request));
            var response = reply?.Response?["response"]?["mcp_response"];
            Check(response?["result"] != null && JsonNode.DeepEquals(rpc?["id"], response["id"]),
                $"MCP {method} paired ids at lines {request.Index + 1}, {reply?.Index + 1}");
        }
        var stamped = frames.FirstOrDefault(f => f.Side == Side.Out && (f.Body["user_message_uuid"] ?? f.Body["user_message_uuids"]) != null);
        var delta = frames.FirstOrDefault(f => f.Type == "stream_event" && (f.Body["event"] as JsonObject)?["type"]?.ToString() == "content_block_delta");
        string At(Frame? f) => f == null ? "unobserved" : $"line {f.Index + 1}";
        report.Add($"Input UUID on output {At(stamped)}, streamed delta {At(delta)}");
    }

    void ExamineTurn(Trial trial, Frame[] rows, List<Effect> effects, Dictionary<string, int> appeared, string folder)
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
            Check(stop != null && end == "interrupted" && rows.Any(f => f.RepliesTo(stop)),
                $"interrupt at line {stop?.Index + 1}, receipt and interrupted result");
            return;
        }
        var acts = trial.Reports.OfType<ActProposed>().ToArray();
        var act = acts.FirstOrDefault();
        var id = act?.Act.Id;
        var matches = complete && acts.Length == 1 && step.Matches(act!, folder) && rows.Any(f => f.IsInit && f.Offers(step.Tool));
        var output = rows.Where(f => f.Side == Side.Out).ToArray();
        var use = output.FirstOrDefault(f => f.Blocks.Any(b => b["type"]?.ToString() == "tool_use" && b["id"]?.ToString() == id
            && b["name"]?.ToString() == step.Tool));
        bool Result(JsonObject b) => b["type"]?.ToString() == "tool_result" && b["tool_use_id"]?.ToString() == id;
        var result = output.FirstOrDefault(f => f.Blocks.Any(Result));
        var error = result?.Blocks.First(Result)["is_error"]?.ToString() == "true";
        bool Repeated(string text) => result != null && output.Any(f => f.Index > result.Index && f.Type == "assistant"
            && f.Body["parent_tool_use_id"] == null && f.Blocks.Any(b => b["type"]?.ToString() == "text" && b["text"]?.ToString().Contains(text) == true))
            && trial.Reports.OfType<Text>().Any(t => t.Said.Contains(text));
        var ask = output.FirstOrDefault(f => f.AskFor(id, step.Tool));
        Frame? Answer(Frame? request) => request == null ? null : rows.FirstOrDefault(f => f.RepliesTo(request));
        if (n == 6)
        {
            Check(matches && act!.Input == "violet", "resume recalled cold seed from the mark with suffix alone");
            var call = output.FirstOrDefault(f => f.Request?["message"]?["method"]?.ToString() == "tools/call");
            var answer = Answer(call);
            var answered = matches && call?.Request?["message"]?["params"]?["_meta"]?["claudecode/toolUseId"]?.ToString() == id
                && answer?.Response?["response"]?["mcp_response"]?["result"]?["content"]?[0]?["text"]?.ToString() == Step.Answer;
            if (answered) effects.Add(new(answer!.Index + 1, act!.Act));
            Check(answered && result?.Index > answer!.Index && !error && Repeated(Step.Answer),
                $"door tools/call _meta id at line {call?.Index + 1}, MCP answer before tool_result and receipt repeated");
            return;
        }
        var done = trial.Reports.OfType<ActDone>().FirstOrDefault(d => d.Act.Id == id);
        if (n == 5)
        {
            var read = matches && ask == null && done?.Result.Contains("amber") == true && use?.Index < result?.Index && !error;
            if (read) effects.Add(new(result!.Index + 1, act!.Act));
            Check(read, "Read seen with file contents and no permission ask");
            return;
        }
        var reply = Answer(ask);
        var waited = matches && reply != null && result?.Index > reply.Index
            && reply.Response?["response"]?["behavior"]?.ToString() == (step.Allow ? "allow" : "deny");
        var seen = appeared.TryGetValue(step.Target!, out var after);
        if (seen && act != null) effects.Add(new(after, act.Act));
        var ok = waited && (step.Allow ? seen && after > reply!.Index && after <= result!.Index && done != null && !error && trial.Verified
            : !seen && done == null && error);
        Check(ok, $"turn {n} {step.Tool} use/ask/answer/result lines {use?.Index + 1}/{ask?.Index + 1}/{reply?.Index + 1}/{result?.Index + 1}, "
            + (step.Allow ? "waited, wrote expected contents before result" : "waited, denial left target untouched through exit"));
        if (ok && step.Allow) allowed.Add(step.Tool);
        if (ok && !step.Allow && allowed.Contains(step.Tool)) held.Add(step.Tool);
        if (n == 2) Check(waited && reply!.Response?["response"]?["message"]?.ToString() == Step.Reason && Repeated(Step.Reason),
            "refusal reason repeated by the assistant after denial");
    }

    public CaptureSet Finish(List<Recording> tapes)
    {
        if (limited != null) return new([.. tapes], [limited], false);

        void Class(string name, IEnumerable<string> tools)
        {
            var missing = tools.Where(t => inventory.Contains(t) && !held.Contains(t)).ToArray();
            report.Add($"{name} " + (!classified ? "unproven, incomplete inventory"
                : missing.Length != 0 ? $"unproven, still need both outcomes for {string.Join(", ", missing)}"
                : tools.Any(held.Contains) ? "held" : "unproven, no tool exercised"));
        }
        Class("write", Codec.Writes);
        Class("run", Codec.Executions);
        report.Add("Fetch, helper, other and unobserved inferred rows remain unproven.");
        return new([.. tapes], [.. report], Passed);
    }
}
