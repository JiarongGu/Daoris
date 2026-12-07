using System.Text.Json.Nodes;
using static Daoris.Drivers.Json;

namespace Daoris.Drivers;

/// <summary>What Codex's `app-server` frames mean to a run, read from the schema `codex app-server generate-json-schema --experimental` prints and the recorded turn
/// (`Recordings/codex-app-server-0.172.0.jsonl`): the sandbox and approvals a mode asks and those a thread says it opened with, the names an ask goes by and the decision that answers it,
/// the kind a typed error is, the reset a snapshot gives, and the tokens a breakdown holds. A shape a newer CLI changes is read as absent, never thrown.</summary>
internal static class CodexShapes
{
    /// <summary>A thread's sandbox (`read-only`, `workspace-write`, `danger-full-access`, or the name a reply gives another) and its every field as the reply gives them (<paramref name="Box"/>,
    /// `{type, writableRoots, networkAccess, …}`), when it asks (`never`, `on-request`, or what a reply names), and who reviews what it asks (`user`, which is the gate, or Codex's own
    /// `auto_review`). Its id is these in Codex's words: what a run reports as the mode it ran in.</summary>
    public sealed record Policy(string Sandbox, string Approval, string Reviewer, JsonObject Box)
    {
        public string Id => $"{Sandbox}{(Sandbox != FullAccess && Box["networkAccess"] is JsonValue v && v.TryGetValue<bool>(out var on) && on ? " with network" : "")}, {Approval}, {Reviewer}";
    }

    const string FullAccess = "danger-full-access";

    // Narrowest first in each: a value not named is wider than every one named (a reply's sandbox, approvals or reviewer this reading does not know).
    static readonly string[] Sandboxes = ["read-only", "workspace-write", FullAccess], Approvals = ["never", "on-request"], Reviewers = ["user", "auto_review"];

    // Each sandbox with every field Codex reports of it (schema 0.172 and 0.174), as a mode asks it: no root beyond the copy, no network, the system's temporary folders writable as Codex's own
    // default has them (builds write there). Every field is stated at the open, so an account's own settings widen none, and a reply that leaves one out is wider.
    static readonly Dictionary<string, JsonObject> Boxes = new()
    {
        ["read-only"] = new() { ["type"] = "readOnly", ["networkAccess"] = false },
        ["workspace-write"] = new() { ["type"] = "workspaceWrite", ["writableRoots"] = new JsonArray(), ["networkAccess"] = false, ["excludeTmpdirEnvVar"] = false, ["excludeSlashTmp"] = false },
        [FullAccess] = new() { ["type"] = "dangerFullAccess" },
    };

    /// <summary>Ask: read-only, asking on request (proved on Windows, 0.172 and 0.174: a write the sandbox refuses is asked about, and lands once allowed). Read: read-only and never asking, so
    /// nothing reaches the gate and a write is refused. Full: full access, no asks. Own: Codex's default, workspace-write with its own review, which asks only about what it finds unsafe (and
    /// may let a write outside the copy run unasked, the 2026-12-07 trial).</summary>
    public static Policy PolicyOf(RunMode mode) => mode switch
    {
        RunMode.Ask => Asked("read-only", "on-request", "user"),
        RunMode.Read => Asked("read-only", "never", "user"),
        RunMode.Full => Asked(FullAccess, "never", "user"),
        _ => Asked("workspace-write", "on-request", "auto_review"),
    };

    static Policy Asked(string sandbox, string approval, string reviewer) => new(sandbox, approval, reviewer, Boxes[sandbox].DeepClone().AsObject());

    /// <summary>What a thread's open states beyond its sandbox's name, in Codex's own config (`thread/start`'s `config`): each of the copy's <paramref name="folders"/> untrusted, so Codex marks
    /// none of them trusted in the account's home (it does on a writable open) and their own `.codex/config.toml` adds nothing; workspace-write's fields, so the home's own widen none; and
    /// <paramref name="shell"/>, git's variables, in the shell's own set, so an account whose shell keeps only its core variables still passes them on.</summary>
    public static JsonObject Stated(Policy asked, IEnumerable<string> folders, IEnumerable<KeyValuePair<string, string>> shell)
    {
        var config = new JsonObject { ["projects"] = new JsonObject(folders.Select(f => KeyValuePair.Create(f, (JsonNode?)new JsonObject { ["trust_level"] = "untrusted" }))) };
        if (asked.Sandbox == "workspace-write")
            config["sandbox_workspace_write"] = new JsonObject(asked.Box.Where(f => f.Key != "type").Select(f => KeyValuePair.Create(Snake(f.Key), f.Value?.DeepClone())));
        foreach (var (name, value) in shell) config["shell_environment_policy.set." + name] = value;
        return config;
    }

    static string Snake(string field) => string.Concat(field.Select(c => char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>The policy a thread's open or resume reply says it runs with (`sandbox`, `approvalPolicy`, `approvalsReviewer`); null where it names no sandbox. Approvals of another shape than a name
    /// (`granular`) are named by their kind.</summary>
    public static Policy? Opened(JsonNode? reply)
    {
        var box = reply?["sandbox"] as JsonObject ?? new JsonObject { ["type"] = Str(reply?["sandbox"]) };
        if (Str(box["type"]) is not { } sandbox) return null;
        var named = Boxes.FirstOrDefault(b => Str(b.Value["type"]) == sandbox).Key ?? sandbox;
        var approval = Str(reply?["approvalPolicy"]) ?? (reply?["approvalPolicy"] as JsonObject)?.FirstOrDefault().Key ?? "";
        return new(named, approval, Str(reply?["approvalsReviewer"]) ?? "", box.DeepClone().AsObject());
    }

    /// <summary>How the policy a thread opened with stands to the one asked: wider (1) where it may do anything more unasked (a wider sandbox, a field of it left out, a root beyond the asked, the
    /// network, temporary folders the asked left out, asks where none were asked, or a reviewer that is not the gate), else narrower (-1) where it may do less, else the same (0).</summary>
    public static int Width(Policy asked, Policy ran)
    {
        static int Rank(string[] order, string value) => Array.IndexOf(order, value) is var at and >= 0 ? at : order.Length;
        var fields = Boxes.GetValueOrDefault(ran.Sandbox)?.Where(f => f.Key != "type") ?? [];
        int[] steps = [Rank(Sandboxes, ran.Sandbox) - Rank(Sandboxes, asked.Sandbox), Rank(Approvals, ran.Approval) - Rank(Approvals, asked.Approval),
            Rank(Reviewers, ran.Reviewer) - Rank(Reviewers, asked.Reviewer), .. fields.Select(f => Wider(f.Key, asked.Box[f.Key] ?? f.Value, ran.Box[f.Key]))];
        return steps.Any(s => s > 0) ? 1 : steps.Any(s => s < 0) ? -1 : 0;
    }

    // One field of a sandbox: one the reply leaves out, or gives in a shape not read here, is wider; roots beyond the asked are wider, fewer narrower; the network on is wider; a temporary
    // folder left writable (`exclude…: false`) is wider.
    static int Wider(string field, JsonNode? asked, JsonNode? ran)
    {
        if (field == "writableRoots")
        {
            if (ran is not JsonArray roots) return 1;
            var (had, has) = ((asked as JsonArray ?? []).Select(Str).ToHashSet(), roots.Select(Str).ToHashSet());
            return has.Except(had).Any() ? 1 : had.Except(has).Any() ? -1 : 0;
        }
        if (ran is not JsonValue r || !r.TryGetValue<bool>(out var now)) return 1;
        var before = asked is JsonValue a && a.TryGetValue<bool>(out var was) && was;
        return now == before ? 0 : now != field.StartsWith("exclude", StringComparison.Ordinal) ? 1 : -1;
    }

    /// <summary>What a run's asks come to under the policy its thread opened with: each to the gate where it asks and the user reviews, Codex's own review first where another does, none past a
    /// read-only sandbox, none at all with full access, and none reaching Daoris in any other sandbox that never asks.</summary>
    public static Asking AskingOf(Policy ran) => (ran.Sandbox, ran.Approval, ran.Reviewer) switch
    {
        (_, not "never", "user") => Asking.Asks,
        (_, not "never", _) => Asking.Review,
        ("read-only", _, _) => Asking.ReadOnly,
        (FullAccess, _, _) => Asking.Full,
        _ => Asking.Own,
    };

    /// <summary>The server requests that ask about an act, v2 and the v1 two an older flow still sends.</summary>
    public static bool IsApproval(string method) => method is "item/commandExecution/requestApproval" or "item/fileChange/requestApproval" or "item/permissions/requestApproval"
        or "execCommandApproval" or "applyPatchApproval";

    /// <summary>An ask, named as ACP's are (`Bash` for a command, `Edit` for a change of files), with the act as its detail; `Permissions` where the agent asks for more than its sandbox gives. An ask of
    /// another thread (a helper's) names it as its opener, for tracing only.</summary>
    public static PermissionAsk Ask(string method, JsonObject p, string thread)
    {
        var (tool, detail) = method switch
        {
            "item/commandExecution/requestApproval" => ("Bash", new JsonObject { ["command"] = Str(p["command"]) }),
            "execCommandApproval" => ("Bash", new JsonObject { ["command"] = string.Join(' ', (p["command"] as JsonArray)?.Select(Str).OfType<string>() ?? []) }),
            "item/permissions/requestApproval" => ("Permissions", new JsonObject { ["permissions"] = p["permissions"]?.DeepClone() }),
            "applyPatchApproval" => ("Edit", new JsonObject { ["files"] = new JsonArray([.. (p["fileChanges"] as JsonObject)?.Select(f => (JsonNode)JsonValue.Create(f.Key)!) ?? []]) }),
            _ => ("Edit", new JsonObject { ["grantRoot"] = Str(p["grantRoot"]) }),
        };
        var from = Str(p["threadId"]) ?? Str(p["conversationId"]);
        return new PermissionAsk(tool, detail.ToJsonString(), Str(p["reason"]) ?? "", from is not null && from != thread ? from : null);
    }

    /// <summary>The answer to an ask, in the decision values of its own method: an allow is once (`accept`, `approved`, the permissions for the turn), never for the session; a deny declines,
    /// with the gate's reason where the method carries one.</summary>
    public static JsonObject Decision(string method, PermissionVerdict verdict, JsonObject p)
    {
        var allow = verdict.Kind == VerdictKind.AllowOnce;
        return method switch
        {
            "item/permissions/requestApproval" => new JsonObject { ["permissions"] = allow ? p["permissions"]?.DeepClone() : new JsonObject(), ["scope"] = "turn" },
            "execCommandApproval" or "applyPatchApproval" => new JsonObject
            {
                ["decision"] = allow ? "approved" : new JsonObject { ["denied"] = new JsonObject { ["rejection"] = verdict.Reason ?? "denied" } },
            },
            _ => new JsonObject { ["decision"] = allow ? "accept" : "decline" },
        };
    }

    /// <summary>The kind of end an error is, from its `codexErrorInfo` (a bare name, or a single-key object across versions, with the HTTP status in it): a usage or spend limit, a sign-out (`unauthorized`,
    /// or a 401 on a connection), an overload or a lost connection, or none of these. A snapshot that says a limit was reached makes any other error a limit.</summary>
    public static Failure Failed(JsonNode? error, JsonNode? limits, string words, DateTimeOffset now)
    {
        var info = error?["codexErrorInfo"];
        var (name, status) = Str(info) is { } bare ? (bare, null) : (info as JsonObject)?.FirstOrDefault() is { Key: { } key } one ? (key, Number(one.Value?["httpStatusCode"])) : ("", null);
        var reached = Str(limits?["rateLimitReachedType"]) is not null;
        if (name == "unauthorized" || (status == 401 && (name.StartsWith("http", StringComparison.Ordinal) || name.StartsWith("response", StringComparison.Ordinal))))
            return new(EndKind.Access, null, null, words);
        if (name is "usageLimitExceeded" or "sessionBudgetExceeded" or "apiKeySpendLimitExceeded" or "projectSpendLimitExceeded" or "organizationSpendLimitExceeded" || reached)
            return new(EndKind.Limit, null, ResetOf(limits) ?? ResetClause.LiftsAt(null, now), words);
        if (name is "serverOverloaded" or "rateLimitExceeded" or "internalServerError" or "flexUnavailable" or "policyCapacityUnavailable" or "httpConnectionFailed"
            or "responseStreamConnectionFailed" or "responseStreamDisconnected" or "responseTooManyFailedAttempts")
            return new(EndKind.Transient, null, null, words);
        return new(EndKind.Fatal, null, null, words);
    }

    /// <summary>When the limit that was reached lifts: the latest reset among the snapshot's windows that are used up; none where no window is.</summary>
    public static DateTimeOffset? ResetOf(JsonNode? limits) =>
        new[] { limits?["primary"], limits?["secondary"] }.Where(w => Number(w?["usedPercent"]) >= 100 && Number(w?["resetsAt"]) is not null)
            .Select(w => DateTimeOffset.FromUnixTimeSeconds((long)Number(w!["resetsAt"])!.Value)).DefaultIfEmpty().Max() is var latest && latest != default ? latest : null;

    /// <summary>Tokens in the run's one shape from a breakdown: Codex's input includes what it read from the cache, so new input is the rest (what was written to the cache included).</summary>
    public static Tokens TokensOf(JsonNode? breakdown)
    {
        static long N(JsonNode? node) => (long)(Number(node) ?? 0);
        return new(N(breakdown?["inputTokens"]) - N(breakdown?["cachedInputTokens"]) + N(breakdown?["cacheWriteInputTokens"]), N(breakdown?["cachedInputTokens"]), N(breakdown?["outputTokens"]));
    }
}
