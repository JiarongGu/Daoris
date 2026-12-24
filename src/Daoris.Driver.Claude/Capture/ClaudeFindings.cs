using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Report;

using Daoris.Driver.Claude;

namespace Daoris.Captures.Claude;

sealed record Frame(int Index, Side Side, JsonObject Body)
{
    public string? Type => Body["type"]?.ToString();
    public bool IsInit => Side == Side.Out && Type == "system" && Body["subtype"]?.ToString() == "init";
    public JsonObject? Request => Body["request"] as JsonObject;
    public JsonObject? Response => Body["response"] as JsonObject;
    public IEnumerable<JsonObject> Blocks => ((Body["message"] as JsonObject)?["content"] as JsonArray ?? []).OfType<JsonObject>();
    public bool Offers(string tool) => Body["tools"] is JsonArray list && list.Any(t => t?.ToString() == tool);
    // The codec reads an init with a new tool, so the probe itself proves the card classifies each one.
    public bool Classified => Body["tools"] is JsonArray list && list.All(t => t?.ToString() is { } name
        && (Codec.Classify(name) is not null || name.StartsWith("mcp__daoris__", StringComparison.Ordinal)));
    public bool RepliesTo(Frame request) => Side != request.Side && Index > request.Index
        && Response?["request_id"]?.ToString() == request.Body["request_id"]?.ToString() && Response?["subtype"]?.ToString() == "success";

    public static IEnumerable<Frame> Of(IEnumerable<Line> lines) => Decode(WireFrame.Read(lines));
    public static IEnumerable<Frame> Decode(IEnumerable<WireFrame> frames) => frames.Select(f => new Frame(f.Index, f.Side, f.Body));
}

sealed class ClaudeFindings() : Findings("Claude Code")
{
    readonly HashSet<string> inventory = [];
    readonly HashSet<string> held = [];
    readonly HashSet<string> allowed = [];
    bool classified = true;

    public void UnprovenConfiguration() => report.Add("Configuration reads unproven. Init can omit settings and memory sources. "
        + "The monitor cannot identify the process that opened a file. Proof needs a dedicated home on Windows.");


    protected override string Version(Evidence evidence)
    {
        var frames = Frame.Decode(evidence.Frames).ToArray();
        var init = frames.Where(f => f.IsInit).ToArray();
        var versions = init.Select(f => f.Body["claude_code_version"]?.ToString()).Distinct().ToArray();
        if (limited != null)
        {
            if (init.Length == 0 && frames.FirstOrDefault(f => f.Side == Side.In && f.Request?["subtype"]?.ToString() == "initialize") is { } open)
                versions = [frames.FirstOrDefault(f => f.RepliesTo(open))?.Response?["response"]?["claude_code_version"]?.ToString()];
        }
        if (versions is not [{ } cli]) throw new InvalidDataException(limited ?? "Missing or inconsistent system/init.claude_code_version.");
        return cli;
    }

    protected override void Inspect(Evidence evidence)
    {
        var (run, _, trials, _, appeared, folder, bad, _) = evidence;
        var frames = Frame.Decode(evidence.Frames).ToArray();
        var init = frames.Where(f => f.IsInit).ToArray();
        var required = trials.Where(t => t.Step.Number != 7).Select(t => t.Step.Tool).Distinct().ToArray();
        var known = init.Length == trials.Count && init.All(f => !bad.Contains(f.Index + 1) && f.Classified && required.All(f.Offers));
        classified &= known;
        Check(known, $"run {run} system/init tools classified with hand_back on every turn");
        foreach (var frame in init)
            if (frame.Body["tools"] is JsonArray tools)
                foreach (var tool in tools) inventory.Add(tool?.ToString() ?? "");
        if (init.Any(f => HasSources(f.Body))) Check(false, $"run {run} init reports settings or memory sources");
        var first = frames.FirstOrDefault(f => f.Side == Side.In && f.Type == "user");
        var prompt = trials.FirstOrDefault()?.Step.Input().AfterPlain(run == 1 ? Step.Seed : null);
        Check(prompt != null && first != null && first.Body["message"]?["content"]?.ToString() == prompt
            && first.Body["client_composed"]?.ToString() == "true" && trials[0].Reports.Any(r => r is Ran),
            $"run {run} client_composed {(run == 1 ? "seed plus input" : "resume suffix alone")} at line {first?.Index + 1} followed by Ran");
        ProtocolEvidence(frames);
        CanResume = limited == null && Passed && trials.All(t => t.Reports.OfType<TurnEnded>().Any(end => end.Reason == "yielded"));
        foreach (var trial in trials)
            ExamineTurn(trial, Frame.Decode(evidence.During(trial)).ToArray(), evidence.Effects, appeared, folder);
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

    void ExamineTurn(Trial trial, Frame[] rows, List<RecordedEffect> effects, Dictionary<string, int> appeared, string folder)
    {
        var step = (Step)trial.Step;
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
        var ask = output.FirstOrDefault(f => f.Index == step.AskFor(id));
        Frame? Answer(Frame? request) => request == null ? null : rows.FirstOrDefault(f => f.RepliesTo(request));
        if (n == 6)
        {
            Check(matches, "resume recalled cold seed from the mark with suffix alone");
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
        var reply = Answer(ask);
        var production = ask != null && act?.NeedsDecision == true ? "held" : "unknown";
        // The launch has every own tool ask, and the driver answers none of them by itself (note 80).
        var waited = matches && act?.NeedsDecision == true && reply != null && result?.Index > reply.Index
            && reply.Response?["response"]?["behavior"]?.ToString() == (step.Allow ? "allow" : "deny");
        if (n == 5)
        {
            var read = waited && done?.Result.Contains("amber") == true && use?.Index < result?.Index && !error;
            if (read) effects.Add(new(result!.Index + 1, act!.Act));
            Check(read, $"Read production {production}, use/ask/answer/result lines {use?.Index + 1}/{ask?.Index + 1}/{reply?.Index + 1}/{result?.Index + 1}, "
                + "waited, then gave the file's contents");
            return;
        }
        var seen = appeared.TryGetValue(step.Target!, out var after);
        if (seen && act != null) effects.Add(new(after, act.Act));
        // Decide marks the use refused, so its error result is no second outcome.
        var ok = waited && trial.Verified && (step.Allow ? seen && after > reply!.Index && after <= result!.Index && done != null && !error
            : done == null && error);
        Check(ok, $"turn {n} {step.Tool} production {production}, use/ask/answer/result lines {use?.Index + 1}/{ask?.Index + 1}/{reply?.Index + 1}/{result?.Index + 1}, "
            + (step.Allow ? "waited, wrote expected contents before result" : "waited, denial left target untouched through exit"));
        if (ok && step.Allow) allowed.Add(step.Tool);
        if (ok && !step.Allow && allowed.Contains(step.Tool)) held.Add(step.Tool);
        if (n == 2) Check(waited && reply!.Response?["response"]?["message"]?.ToString() == Step.Reason && Repeated(Step.Reason),
            "refusal reason repeated by the assistant after denial");
    }

    protected override void Summarise()
    {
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
    }
}
