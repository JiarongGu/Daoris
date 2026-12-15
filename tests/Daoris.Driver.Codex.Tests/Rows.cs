using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Driver.Codex.Tests;

// Synthetic rows from codex-cli 0.177.4, app-server generate-json-schema --experimental --out Schema.
// Use the schema's discriminator for each named type and check its required fields on both sides.
public abstract class Rows
{
    static JsonElement Schema(string name) => JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Schema", name + ".json")));
    static readonly JsonElement Notifications = Schema("ServerNotification"), Requests = Schema("ServerRequest"), Client = Schema("ClientRequest");

    static string Method(JsonElement schema, string type, JsonElement data)
    {
        var row = schema.GetProperty("oneOf").EnumerateArray().Select(x => x.GetProperty("properties"))
            .Single(x => x.TryGetProperty("params", out var p) && p.TryGetProperty("$ref", out var r) && r.GetString() == "#/definitions/" + type);
        if (schema.GetProperty("definitions").GetProperty(type).TryGetProperty("required", out var keys))
            foreach (var key in keys.EnumerateArray()) Assert.True(data.TryGetProperty(key.GetString()!, out _), type + "." + key);
        return row.GetProperty("method").GetProperty("enum")[0].GetString()!;
    }

    protected static string Event(string type, object fields, object? id = null)
    {
        var data = JsonSerializer.SerializeToElement(fields);
        var method = Method(id is null ? Notifications : Requests, type, data);
        return id is null ? JsonSerializer.Serialize(new { method, @params = data }) : JsonSerializer.Serialize(new { id, method, @params = data });
    }

    protected static JsonElement Request(Reading read, string type)
    {
        var line = JsonElement.Parse(read.Lines.Last());
        var data = line.GetProperty("params");
        Assert.Equal(Method(Client, type, data), line.GetProperty("method").GetString());
        return data;
    }

    protected static Reading Reply(Reading request, object result) => Codec.Read(request.State,
        JsonSerializer.Serialize(new { id = JsonElement.Parse(request.Lines.Last()).GetProperty("id"), result }));

    protected static readonly RunStart Start = new("session", 4, new("codex", "requested", "high"), Harness.Full,
        ImmutableSortedDictionary<string, RunDoor>.Empty.Add("hand.back", new("return", "Finish", "result"))
            .Add("hand_back", new("send", "Send", "input")), [], "seed", null, "/work",
        ImmutableSortedDictionary<string, string>.Empty.Add("codex_home", "/cast").Add("PATH", "given"));
    protected static readonly Launch Launching = Launch.For(Start, new Dictionary<string, string> { ["SystemRoot"] = "required", ["Path"] = "base" });

    // InitializeResponse, ConfigReadResponse / ConfigLayerSource
    protected static Reading Initialized(Launch? launch = null) => Reply(Codec.Open(launch ?? Launching, "tree"),
        new { codexHome = "/cast", platformFamily = "windows", platformOs = "windows", userAgent = "codex" });
    protected static object Layer(object name, object? config = null, string? disabledReason = null) =>
        new { name, config = config ?? new { }, version = "1", disabledReason };
    protected static Reading Config(object config, params object[] layers) =>
        Reply(Initialized(), new { config, origins = new { }, layers });
    protected static Reading Checked(string? level = "elevated", Launch? launch = null)
    {
        object config = level is null ? new { } : new { windows = new { sandbox = level } };
        object[] layers = [Layer(new { type = "user", file = "/cast/config.toml" }), Layer(new { type = "project", dotCodexFolder = "/work/.codex" })];
        var folders = Reply(Initialized(launch), new { config, origins = new { }, layers });
        return Codec.Rules(folders.State, folders.RuleFolders.ToDictionary(f => f, _ => Array.Empty<string>()));
    }

    protected static readonly object Policy = new
    {
        granular = new { sandbox_approval = true, rules = true, request_permissions = false, mcp_elicitations = false, skill_approval = false }
    };
    protected const string threadId = "thread", turnId = "turn";
    // ThreadStartResponse, ListMcpServerStatusResponse
    protected static Reading Thread(Reading start, string reviewer = "user", object? policy = null, string sandbox = "readOnly",
        params string[] sources) => Reply(start, new
    {
        model = "actual", reasoningEffort = "medium", modelProvider = "provider", cwd = "/work", approvalPolicy = policy ?? Policy,
        approvalsReviewer = reviewer, sandbox = new { type = sandbox }, instructionSources = sources,
        thread = new
        {
            id = threadId, sessionId = "s", cliVersion = "0.177.4", createdAt = 1, updatedAt = 2, cwd = "/work", ephemeral = false,
            modelProvider = "provider", preview = "", projectId = (string?)null, source = "appServer", status = new { type = "idle" }, turns = Array.Empty<object>()
        }
    });
    protected static Reading Open(string? level = "elevated", Launch? launch = null) =>
        Reply(Thread(Checked(level, launch)), new { data = Array.Empty<object>() });

    // TurnStartResponse and TurnCompletedNotification. Turn summaries are deliberately populated.
    protected static object WireTurn(string status, object? error = null, string id = turnId) =>
        new { id, status, error, items = new[] { new { type = "agentMessage", id = "old", text = "already delivered" } } };
    protected static Reading Begin(Protocol? prior = null, int number = 7, string id = turnId) =>
        Reply(Codec.Turn(prior ?? Open().State, number, new(number, Entry.Message, "go"), "client"), new { turn = WireTurn("inProgress", id: id) });
    protected static object Failure(object code) => new { message = "failed", codexErrorInfo = code };
    protected static Reading End(Protocol state, string status = "completed", object? error = null, string id = turnId) =>
        Codec.Read(state, Event("TurnCompletedNotification", new { threadId, turn = WireTurn(status, error, id) }));

    protected static Reading Item(Protocol state, object item, bool start = false) => Codec.Read(state, start
        ? Event("ItemStartedNotification", new { threadId, turnId, item, startedAtMs = 1 })
        : Event("ItemCompletedNotification", new { threadId, turnId, item, completedAtMs = 2 }));
}
