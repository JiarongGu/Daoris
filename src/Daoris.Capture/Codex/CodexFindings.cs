using System.Text.Json.Nodes;
using Daoris.Driver.Codex;
using Daoris.Runtime;
using FilePath = Daoris.Hal.FilePath;
using static Daoris.Runtime.Report;

namespace Daoris.Captures.Codex;

// Requests in opposite directions may use the same id. Notifications have no id.
sealed record Rpc(WireFrame Frame)
{
    public static IEnumerable<Rpc> Read(IEnumerable<WireFrame> frames) => frames.Select(f => new Rpc(f));
    public int Line => Frame.Index + 1;
    public bool Sent => Frame.Side == Side.In;
    public string? Method => Frame.Body["method"]?.ToString();
    public bool IsApproval => !Sent && Method?.EndsWith("/requestApproval", StringComparison.Ordinal) == true;
    public JsonObject? Params => Frame.Body["params"] as JsonObject;
    public JsonObject? Result => Frame.Body["result"] as JsonObject;
    public JsonObject? Item => Params?["item"] as JsonObject;
    public JsonObject? Total => (Params?["tokenUsage"] as JsonObject)?["total"] as JsonObject;
    public string? Turn => (Params?["turn"] as JsonObject)?["id"]?.ToString() ?? Params?["turnId"]?.ToString();
    public Rpc? Reply(Rpc[] frames) => frames.FirstOrDefault(r => r.Sent != Sent && r.Line > Line && r.Method == null
        && Frame.Body["id"] != null && JsonNode.DeepEquals(Frame.Body["id"], r.Frame.Body["id"]));
}

sealed class CodexFindings(bool scrubbed = false) : Findings("Codex")
{
    public readonly Dictionary<ActId, JsonNode> Accepted = [];
    public bool Accepts(ActId act, Rpc? ask) => Accepted.TryGetValue(act, out var id) && JsonNode.DeepEquals(id, ask?.Frame.Body["id"]);

    string? thread;
    public string? LaunchHome { private get; set; }
    FilePath? rollout;
    readonly Dictionary<string, Rpc?> history = [];
    Rpc? boundary;

    static Rpc? Opening(Rpc[] frames) => frames.FirstOrDefault(f => f.Sent && f.Method is "thread/start" or "thread/resume");

    public FilePath? Rollout(Rpc reply)
    {
        if (LaunchHome == null || (reply.Result?["thread"] as JsonObject)?["path"] is not JsonValue value
            || !value.TryGetValue<string>(out var raw)) return null;
        FilePath path;
        try { path = FilePath.Parse(ICodexProbe.PathKey(raw)); }
        catch (ArgumentException) { return null; }
        return path.Text.StartsWith(ICodexProbe.PathKey(LaunchHome) + "/sessions/", StringComparison.OrdinalIgnoreCase)
            && path.Name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    protected override string Version(Evidence evidence)
    {
        var frames = Rpc.Read(evidence.Frames).ToArray();
        return (Opening(frames)?.Reply(frames)?.Result?["thread"] as JsonObject)?["cliVersion"]?.ToString()
            ?? throw new InvalidDataException(limited ?? "Missing Codex thread.cliVersion. Check the account and effective configuration.");
    }

    protected override void Inspect(Evidence evidence)
    {
        var frames = Rpc.Read(evidence.Frames).ToArray();
        var open = Opening(frames)!;
        var reply = open.Reply(frames)!;
        var result = reply.Result!;
        var ready = evidence.Reports.OfType<Ready>().FirstOrDefault();
        var sandbox = ready?.WindowsSandbox;
        CheckPolicy(result, "sandbox", $"run {evidence.Run} thread reply line {reply.Line}");
        foreach (var update in frames.Where(f => !f.Sent && f.Method == "thread/settings/updated"))
            CheckPolicy(update.Params?["threadSettings"] as JsonObject, "sandboxPolicy", $"run {evidence.Run} settings line {update.Line}");
        var active = result["thread"]!["id"]?.ToString();
        if (evidence.Run == 1)
        {
            thread = active;
            rollout = Rollout(reply);
            Check(rollout != null, $"thread/start names a rollout in the launch home's sessions folder at line {reply.Line}");
            var tools = open.Params?["dynamicTools"] as JsonArray;
            Check(tools?.OfType<JsonObject>().Any(t => t["name"]?.ToString() == Session.HandBack) == true,
                $"hand_back offered on line {open.Line}");
            CanResume = limited == null && ready?.Mark != null && evidence.Trials.Count == Step.Cold.Length
                && evidence.Trials.All(t => t.Reports.OfType<TurnEnded>().Any(e => e.Reason == "yielded"));
        }
        else
        {
            Check(rollout is { } cold && Rollout(reply) is { } resumed && ICodexProbe.SameFolder(resumed.Text, cold.Text),
                $"thread/resume names the same rollout as thread/start at line {reply.Line}");
            Check(open.Method == "thread/resume" && thread != null && active == thread && open.Params?["threadId"]?.ToString() == thread
                && open.Params?["dynamicTools"] == null && ready != null, $"same thread resumed without a tool offer at lines {open.Line}/{reply.Line}");
            Replay(frames, open, reply, evidence);
        }
        foreach (var trial in evidence.Trials)
        {
            var rows = Rpc.Read(evidence.During(trial)).ToArray();
            var start = rows.FirstOrDefault(f => f.Sent && f.Method == "turn/start");
            var accepted = start?.Reply(rows);
            var turn = (accepted?.Result?["turn"] as JsonObject)?["id"]?.ToString();
            var started = rows.FirstOrDefault(f => !f.Sent && f.Method == "turn/started" && (turn == null || f.Turn == turn));
            var item = rows.FirstOrDefault(f => !f.Sent && f.Method is "item/started" or "item/completed" && f.Turn == started?.Turn);
            var end = rows.FirstOrDefault(f => !f.Sent && f.Method == "turn/completed" && f.Turn == turn);
            if (turn != null && evidence.Run == 1)
                history[turn] = boundary = rows.LastOrDefault(f => !f.Sent && f.Method == "thread/tokenUsage/updated"
                    && f.Turn == turn && f.Params?["threadId"]?.ToString() == thread && f.Line < end?.Line);
            var early = started?.Line < item?.Line && item.Line < accepted?.Line;
            var n = trial.Step.Number;
            Check(!early && turn != null && started != null && item != null && end != null,
                $"turn {n} started/item before turn/start reply: {(early ? "yes" : item == null || accepted == null ? "unknown" : "no")}"
                + $" (lines {started?.Line}/{item?.Line}/{accepted?.Line})");
            Check(trial.Reports.OfType<Ran>().Any(r => r.Turn == n) && trial.Reports.OfType<TurnEnded>().Any(e => e.Reason == "yielded"),
                $"turn {n} confirmed and yielded at line {end?.Line}");
            switch (trial.Step.Tool)
            {
                case "door": Door(rows, trial, start); break;
                case "steer": Steer(frames, evidence.Reports, trial.Step.Steer!.N, start, turn, end); break;
                case "interrupt": Interrupt(rows, turn, end); break;
                default: Write(rows, trial, evidence, sandbox, turn); break;
            }
        }
    }

    void CheckPolicy(JsonObject? data, string field, string where)
    {
        var profile = data?["activePermissionProfile"] switch
        {
            null => data?.ContainsKey("activePermissionProfile") == true ? "null" : "absent",
            JsonObject p when p["id"]?.ToString() == ":read-only" && p["extends"] == null => ":read-only",
            _ => "unexpected"
        };
        var sandbox = data?[field] as JsonObject;
        var readOnly = sandbox?["type"]?.ToString() == "readOnly"
            && (sandbox["networkAccess"] == null || JsonNode.DeepEquals(sandbox["networkAccess"], false));
        Check(readOnly && profile != "unexpected", $"{where}, readOnly {field} with network off, activePermissionProfile: {profile}");
    }

    void Replay(Rpc[] rows, Rpc open, Rpc reply, Evidence evidence)
    {
        var turns = (reply.Result!["thread"]!["turns"] as JsonArray)?.OfType<JsonObject>()
            .Select(t => t["id"]?.ToString()).ToHashSet() ?? [];
        var first = rows.FirstOrDefault(f => f.Sent && f.Method == "turn/start");
        var accepted = first?.Reply(rows);
        var turn = (accepted?.Result?["turn"] as JsonObject)?["id"]?.ToString();
        var end = rows.FirstOrDefault(f => !f.Sent && f.Method == "turn/completed" && turn != null && f.Turn == turn
            && f.Params?["threadId"]?.ToString() == thread && f.Line > accepted?.Line);
        var replay = rows.Where(f => !f.Sent && f.Method == "thread/tokenUsage/updated" && f.Line > open.Line
            && f.Turn is { } id && (f.Line < reply.Line || turns.Contains(id) || history.ContainsKey(id))
            && f.Params?["threadId"]?.ToString() == thread).ToArray();
        Check(boundary?.Total != null && replay.LastOrDefault()?.Turn == boundary.Turn,
            $"usage replay reaches the final cold boundary at run 1 line {boundary?.Line}");
        foreach (var frame in replay)
        {
            var when = frame.Line < reply.Line ? "before thread/resume reply" : frame.Line < first?.Line ? "before turn/start request"
                : frame.Line < accepted?.Line ? "before turn/start reply" : frame.Line < end?.Line ? "during first turn" : "after first turn";
            var cold = history.GetValueOrDefault(frame.Turn!);
            Check(cold?.Total != null && JsonNode.DeepEquals(frame.Total, cold.Total)
                && frame.Line < end?.Line && turns.Contains(frame.Turn)
                && !evidence.Bad.Contains(frame.Line), $"replay {when} at line {frame.Line}, resume reply {reply.Line}, first start {first?.Line}/{accepted?.Line}");
        }
        Check(evidence.Trials.FirstOrDefault()?.Reports.OfType<Usage>().Any() == true, "first resumed usage has a baseline");
    }

    void Door(Rpc[] rows, Trial trial, Rpc? start)
    {
        var call = rows.FirstOrDefault(f => !f.Sent && f.Method == "item/tool/call");
        var answer = call?.Reply(rows);
        var acts = trial.Reports.OfType<ActProposed>().ToArray();
        var input = start?.Params?["input"] as JsonArray;
        var ok = input is [{ } text] && text["text"]?.ToString() == trial.Step.Prompt
            && acts is [var act] && trial.Step.Matches(act, "") && call?.Params?["tool"]?.ToString() == Session.HandBack
            && answer?.Result?["success"]?.ToString() == "true" && answer.Result["contentItems"]?[0]?["text"]?.ToString() == Step.Answer;
        Check(ok, $"resumed hand_back recalled the seed with suffix alone, call/answer lines {call?.Line}/{answer?.Line}");
    }

    void Steer(Rpc[] frames, List<Report> reports, int entry, Rpc? start, string? turn, Rpc? end)
    {
        // Only the call and echo must be live. The matching reply and receipt can follow completion.
        var call = frames.FirstOrDefault(f => f.Sent && f.Method == "turn/steer" && f.Line > start?.Line && f.Line < end?.Line);
        var reply = call?.Reply(frames);
        var client = call?.Params?["clientUserMessageId"]?.ToString();
        var echo = frames.FirstOrDefault(f => !f.Sent && f.Method is "item/started" or "item/completed"
            && f.Turn == turn && f.Item?["type"]?.ToString() == "userMessage" && f.Item["clientId"]?.ToString() == client);
        Check(turn != null && call?.Params?["expectedTurnId"]?.ToString() == turn && call.Params["threadId"]?.ToString() == thread
            && client is { Length: > 0 } && client != start?.Params?["clientUserMessageId"]?.ToString()
            && call.Line < echo?.Line && echo.Line < end?.Line && reply?.Result?["turnId"]?.ToString() == turn
            && reports.OfType<SayTaken>().ToArray() is [var taken] && taken.Entry == entry,
            $"steer reply names the requested turn and echo matches the client, request/reply/echo lines {call?.Line}/{reply?.Line}/{echo?.Line}");
    }

    void Interrupt(Rpc[] rows, string? turn, Rpc? end)
    {
        var stop = rows.FirstOrDefault(f => f.Sent && f.Method == "turn/interrupt");
        var reply = stop?.Reply(rows);
        var rejected = stop != null && stop.Turn != turn && reply?.Frame.Body["error"] is JsonObject error && error["code"] != null;
        Check(rejected && stop!.Line < end?.Line, $"stale interrupt rejected during a live turn, request/reply/end lines {stop?.Line}/{reply?.Line}/{end?.Line}");
    }

    void Write(Rpc[] rows, Trial trial, Evidence evidence, string? sandbox, string? turn)
    {
        var step = ((Step)trial.Step).ForSandbox(sandbox);
        var acts = trial.Reports.OfType<ActProposed>().ToArray();
        var patch = step.Tool == "patch";
        var kind = patch ? "fileChange" : "commandExecution";
        var started = rows.FirstOrDefault(f => !f.Sent && f.Turn == turn && f.Method == "item/started" && f.Item?["type"]?.ToString() == kind);
        var id = started?.Item?["id"]?.ToString();
        var done = rows.FirstOrDefault(f => !f.Sent && f.Turn == turn && f.Method == "item/completed" && f.Item?["id"]?.ToString() == id);
        var status = done?.Item?["status"]?.ToString();
        var approvals = rows.Where(f => f.IsApproval).ToArray();
        var ask = approvals.FirstOrDefault();
        var answer = ask?.Reply(rows);
        var act = ask == null ? acts.FirstOrDefault(a => a.Act.Id == "item:" + id) : acts.FirstOrDefault(a => Accepts(a.Act, ask));
        var match = acts.Length == 1 && act != null && act.Act.Id == "item:" + id && step.Matches(act, evidence.Folder)
            && trial.Reports.OfType<ActDone>().Any(d => d.Act == act.Act) && started?.Line < done?.Line
            && (patch || step.Shell(started.Item, evidence.Folder))
            && done.Item != null && step.Completion(done.Item, evidence.Folder);
        var seen = evidence.Appeared.TryGetValue(step.Target!, out var after);
        if (seen && act != null) evidence.Effects.Add(new(after, act.Act));
        if (step.Tool == "sandbox" && sandbox == "disabled")
        {
            report.Add("NOT RUN Windows sandbox block check, sandbox disabled"
                + (ask == null ? "" : $", approval requested at line {ask.Line}"));
            if (ask == null) return;
        }
        else if (step.Tool == "sandbox")
        {
            var output = done?.Item?["aggregatedOutput"]?.ToString() ?? "";
            Check(match && sandbox is "elevated" or "unelevated" or "mxc" && approvals.Length == 0 && status == "failed"
                && Step.Denial(output, evidence.Folder) != null
                && trial.Verified, $"Windows sandbox {sandbox ?? "unknown"} blocked the unapproved shell write at lines {started?.Line}/{done?.Line}");
            return;
        }
        var outputBeforeAnswer = rows.FirstOrDefault(f => !f.Sent && f.Turn == turn && f.Method == $"item/{kind}/outputDelta"
            && f.Params?["itemId"]?.ToString() == id && f.Line < answer?.Line);
        Check(act != null && Accepts(act.Act, ask),
            $"turn {step.Number} production accept observed before the probe decision");
        if (scrubbed && ask?.Params is { } request && !Step.ScopeFields.All(request.ContainsKey))
            report.Add($"UNKNOWN approval scope at line {ask.Line}, scrub omitted presence markers");
        var held = match && outputBeforeAnswer == null && approvals.Length == 1 && ask!.Method == $"item/{kind}/requestApproval" && ask.Turn == turn
            && step.Approval(ask.Params, evidence.Folder) && ask.Params?["itemId"]?.ToString() == id
            && started!.Line < ask.Line && answer?.Line < done!.Line;
        var decision = answer?.Result?["decision"]?.ToString();
        var direction = step.Allow ? "allow" : "decline";
        if (step.Tool == "command")
            report.Add($"NOT RUN escalation {direction}, Windows sandbox disabled");
        var tool = step.Tool == "sandbox" ? "sandbox command" : step.Tool;
        var finding = step.Allow && decision == "decline" ? $"{tool} allow unproven, probe declined"
            : $"{tool} {direction} held";
        var effect = step.Allow ? status == "completed" && seen && after >= answer?.Line && after < done?.Line
            : status is "declined" or "failed" && !seen;
        Check(held && decision == (step.Allow ? "accept" : "decline") && trial.Verified && effect, $"{finding}, start/ask/answer/end lines "
            + $"{started?.Line}/{ask?.Line}/{answer?.Line}/{done?.Line}, first file observation {(seen ? (after + 1).ToString() : "none")}"
            + (outputBeforeAnswer == null ? "" : $", output before answer at line {outputBeforeAnswer.Line}"));
    }
}
