using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex;

public sealed partial class Codec
{
    static readonly HashSet<string> Methods =
    [
        "turn/started", "turn/completed", "thread/tokenUsage/updated", "turn/moderationMetadata", "model/rerouted", "thread/started",
        "mcpServer/startupStatus/updated", "hook/started", "hook/completed", "thread/settings/updated", "account/rateLimits/updated",
        "serverRequest/resolved", "thread/status/changed", "thread/name/updated", "thread/readState/changed", "thread/section/changed",
        "configWarning", "windowsSandbox/setupCompleted", "remoteControl/status/changed", "account/login/completed", "account/updated",
        "skills/changed", "warning", "deprecationNotice", "app/list/updated", "item/started", "item/completed", "item/agentMessage/delta",
        "item/commandExecution/outputDelta", "item/fileChange/patchUpdated", "thread/compacted", "error", "turn/plan/updated",
        "turn/diff/updated", "item/reasoning/summaryTextDelta", "item/reasoning/summaryPartAdded", "item/reasoning/textDelta",
        "item/plan/delta", "item/fileChange/outputDelta", "item/commandExecution/terminalInteraction",
    ];

    static readonly HashSet<string> RequestMethods =
        ["item/tool/call", "item/commandExecution/requestApproval", "item/fileChange/requestApproval", "item/tool/requestUserInput"];

    static readonly HashSet<string> Approvals =
        ["item/commandExecution/requestApproval", "item/fileChange/requestApproval", "item/permissions/requestApproval", "execCommandApproval", "applyPatchApproval"];

    void Receive(string method, JsonElement p, string line)
    {
        if (p.Optional("threadId") is { } thread && thread != state.Thread) throw new Broken("foreign thread");
        var turnId = method is "turn/started" or "turn/completed" ? p.GetProperty("turn").Name("id") : p.Optional("turnId");
        // A bad snapshot invalidates the baseline. Later replay still belongs to history.
        if (request == null && method == "thread/tokenUsage/updated" && turnId != null
            && (state.Stage == Stage.Thread || state.ReplayTurns?.Contains(turnId) == true
                || state is { Launch.ResumeThread: null, First: true, Turn: null }))
        {
            p.Name("threadId");
            if (state.ReplayTurns != null) Snapshot(p, line, replay: true);
            return;
        }
        // Until the next start, the first unseen id on this thread identifies the rejected turn.
        if (state.AwaitingEndedTurnId && turnId != null && p.Has("threadId") && !state.EndedTurns.Contains(turnId))
            state = state with { AwaitingEndedTurnId = false, EndedTurns = state.EndedTurns.Add(turnId) };
        if (turnId != null && state.EndedTurns.Contains(turnId))
        {
            if (request is { } late) lines.Add(Error(late, -32602));
            return;
        }
        if (request is null && method == "turn/moderationMetadata")
        {
            // Opaque metadata (even null) can precede the reply. Check an
            // established turn id, but never establish one from this notice.
            p.Name("threadId");
            var id = p.Name("turnId");
            _ = p.GetProperty("metadata");
            if (Current.Id is not null) Bind(id);
            return;
        }
        if (request is null && method == "model/rerouted")
        {
            p.Name("threadId");
            var id = p.Name("turnId");
            var model = p.Name("toModel");
            if (state.Turn is not null) Bind(id);
            if (state.Turn is { Accepted: false }) Current = Current with { Reroute = model };
            else Observe(model, effort: null);   // the level it had was the other model's
            return;
        }
        if (turnId != null && method is not ("turn/started" or "turn/completed"))
        {
            if (!Current.Accepted) throw new Broken("event before turn/start reply");
            Bind(turnId);
        }
        if (request is { } rpc)
        {
            Request(method, p, rpc);
            return;
        }
        switch (method)
        {
            case "thread/started":
                var id = p.GetProperty("thread").Name("id");
                if (state.Thread != id && (state.Stage != Stage.Thread || state.Thread != null)) throw new Broken("foreign thread");
                state = state with { Thread = id };
                break;
            case "mcpServer/startupStatus/updated" when state.Knows(p.Name("name")):
                break;
            case "mcpServer/startupStatus/updated" or "hook/started" or "hook/completed":
                throw new Broken("unexpected MCP server or hook");
            case "thread/settings/updated":
                p.Name("threadId");
                var settings = p.GetProperty("threadSettings");
                Policy(settings, "sandboxPolicy");
                state = state with { Set = new(settings.Name("model"), settings.Optional("effort")) };
                Observe(state.Set.Model!, state.Set.Effort);
                if (state.Turn is { Reroute: not null }) Current = Current with { Reroute = null };
                break;
            case "turn/started" or "turn/completed":
                p.Name("threadId");
                var turn = p.GetProperty("turn");
                if (method == "turn/completed" && !Current.Accepted) throw new Broken("end before turn/start reply");
                Bind(turnId!);
                if (method == "turn/completed") End(turn, line);
                break;
            case "account/rateLimits/updated": Quotas(p); break;
            case "serverRequest/resolved":
                p.Name("threadId");
                Resolved(RpcId(p.GetProperty("requestId")));
                break;
            case "thread/status/changed" or "thread/name/updated" or "thread/readState/changed" or "thread/section/changed"
                or "configWarning" or "windowsSandbox/setupCompleted" or "remoteControl/status/changed" or "account/login/completed"
                or "account/updated" or "skills/changed" or "warning" or "deprecationNotice" or "app/list/updated": break;
            default:
                p.Name("threadId");
                p.Name("turnId");
                switch (method)
                {
                    case "thread/tokenUsage/updated": Snapshot(p, line); break;
                    case "item/started" or "item/completed": Item(p.GetProperty("item"), method == "item/started"); break;
                    case "item/agentMessage/delta":
                        Identify(p.Name("itemId"), "agentMessage");
                        reports.Add(new Partial(Current.Number, p.Text("delta")));
                        break;
                    case "item/commandExecution/outputDelta": Output(p); break;
                    case "item/fileChange/patchUpdated":
                        var patch = p.Name("itemId");
                        Identify(patch, "fileChange");
                        Save(patch, Changing(p.GetProperty("changes"), Current.Items[patch]));
                        break;
                    case "thread/compacted": Compacted(); break;
                    case "error":
                        if (!p.GetProperty("willRetry").GetBoolean() && Current.Failure == null)
                            Current = Current with { Failure = Failure(p.GetProperty("error")) };
                        break;
                    case "turn/plan/updated":
                        reports.Add(new Progress(Current.Number, p.GetProperty("plan").EnumerateArray()
                            .Select(step => new PlanStep(step.Text("step"), step.Name("status"))).ToArray()));
                        break;
                    case "turn/diff/updated":
                        reports.Add(new Progress(Current.Number, Patch: p.Text("diff")));
                        break;
                    case "item/reasoning/summaryTextDelta" or "item/reasoning/summaryPartAdded" or "item/reasoning/textDelta"
                        or "item/plan/delta" or "item/fileChange/outputDelta"
                        or "item/commandExecution/terminalInteraction": break;
                    default: throw new JsonException();
                }
                break;
        }
    }

    void Policy(JsonElement reply, string key)
    {
        if (reply.Has("activePermissionProfile"))
        {
            var profile = reply.GetProperty("activePermissionProfile");
            if (profile.Name("id") != ":read-only" || profile.Has("extends")) throw new Broken("unexpected permission profile");
        }
        var sandbox = reply.GetProperty(key);
        if (sandbox.Name("type") != "readOnly" || sandbox.Flag("networkAccess") || reply.Name("approvalsReviewer") != "user"
            || !JsonElement.DeepEquals(state.Launch.Approvals, reply.GetProperty("approvalPolicy")))
            throw new Broken("unexpected thread policy");
    }

    void Observe(string model, string? effort)
    {
        state = state with { Model = model, Effort = effort };
        if (state.Turn is { Confirmed: true }) Evidence();
    }

    void Evidence() => reports.Add(new Ran(Current.Number, "codex", null, state.Model, state.Effort));

    void Compacted()
    {
        if (!Current.Compacted) reports.Add(new ProviderCompacted());
        Current = Current with { Compacted = true };
    }

    void Identify(string id, string type)
    {
        if (Current.Completed.Contains(id) || Current.Kinds.TryGetValue(id, out var seen) && seen != type) throw new JsonException();
        Current = Current with { Kinds = Current.Kinds.SetItem(id, type) };
    }

    void Item(JsonElement item, bool start)
    {
        var id = item.Name("id");
        var type = item.Name("type");
        Identify(id, type);
        if (!start) Current = Current with { Completed = Current.Completed.Add(id) };
        switch (type)
        {
            case "userMessage":
                var client = item.Name("clientId");
                if (Current.Users.TryGetValue(id, out var previous) && previous != client) throw new JsonException();
                Current = Current with { Users = Current.Users.SetItem(id, client) };
                // The echo can straddle the receipt. It never confirms the turn's original input.
                if (Current.SteerClients.Contains(client)) break;
                if (client != Current.ClientId) throw new JsonException();
                if (!Current.Confirmed) Evidence();
                Current = Current with { Confirmed = true };
                break;
            case "agentMessage":
                if (!start) reports.Add(new Text(Current.Number, item.Text("text")));
                break;
            case "reasoning":
                if (start) break;
                var content = item.Field("content");
                var parts = content.ValueKind == JsonValueKind.Array && content.GetArrayLength() > 0 ? content : item.Field("summary");
                if (parts.ValueKind != JsonValueKind.Undefined && parts.GetArrayLength() > 0)
                    reports.Add(new Thought(Current.Number, string.Join('\n', parts.EnumerateArray().Select(x => x.GetString() ?? throw new JsonException()))));
                break;
            case "contextCompaction": if (!start) Compacted(); break;
            case "hookPrompt": throw new Broken("unexpected hook");
            case "plan":
                if (!start) reports.Add(new Progress(Current.Number, [new(item.Text("text"))]));
                break;
            case "dynamicToolCall" or "functionCallOutput": break;
            default: NativeItem(item, type, id, start); break;
        }
    }

    TurnEnded Failure(JsonElement error)
    {
        var info = error.Field("codexErrorInfo");
        var code = info.ValueKind switch
        {
            JsonValueKind.String => info.GetString(),
            JsonValueKind.Object when info.GetPropertyCount() == 1 => info.EnumerateObject().First().Name,
            _ => null
        };
        var n = Current.Number;
        switch (code)
        {
            case "usageLimitExceeded" or "apiKeySpendLimitExceeded" or "projectSpendLimitExceeded" or "organizationSpendLimitExceeded":
                return new(n, "limited");
            case "contextWindowExceeded": return new(n, "overflow");
            // The account or the service cannot serve, whatever was asked. A policy, a sandbox or a bad request says nothing about another provider.
            case "unauthorized" or "modelNotFound": return TurnEnded.ProviderFailure(n, code, Outage.Lasting);
            case "rateLimitExceeded" or "serverOverloaded" or "internalServerError" or "flexUnavailable" or "policyCapacityUnavailable":
                return TurnEnded.ProviderFailure(n, code, Outage.Passing);
            case "httpConnectionFailed" or "responseStreamConnectionFailed" or "responseStreamDisconnected" or "responseTooManyFailedAttempts":
                var http = info.Field(code).Field("httpStatusCode");
                return TurnEnded.ProviderFailure(n, code, TurnEnded.OutageOf(http.ValueKind == JsonValueKind.Number ? http.GetInt32() : null));
            default: return TurnEnded.ProviderFailure(n, code ?? error.Text("message"));
        }
    }

    void End(JsonElement turn, string line)
    {
        // The thread and accepted turn already match. A bad outcome still ends it.
        TurnEnded end;
        try
        {
            end = turn.Name("status") switch
            {
                "completed" => new TurnEnded(Current.Number, "yielded"),
                "interrupted" => new TurnEnded(Current.Number, "interrupted"),
                "failed" when turn.Has("error") => Failure(turn.GetProperty("error")),
                "failed" => TurnEnded.ProviderFailure(Current.Number, "failed"),
                _ => throw new JsonException()
            };
        }
        catch (Exception e) when (InvalidData(e))
        {
            reports.Add(new Malformed(line));
            end = TurnEnded.ProviderFailure(Current.Number, "invalid turn/completed outcome");
        }
        end = Current.Failure ?? end;
        Flush();
        Account(end.Reason == "overflow");
        state = state with { ReplayTurns = null };
        if (end.Reason == "limited") reports.Add(new LimitHit(Resets: Reset()));
        reports.Add(end);
        ReleaseTurn();
    }
}
