using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Driver.Codex.Tests;

// Validate complete synthetic frames, including nested items, against the CLI version in Schema/VERSION.
public abstract class Rows
{
    static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Schema");
    static readonly Dictionary<string, JsonElement> Schemas = Directory.EnumerateFiles(Folder, "*.json", SearchOption.AllDirectories)
        .ToDictionary(path => Path.GetFileNameWithoutExtension(path), path => JsonElement.Parse(File.ReadAllText(path)));

    // Only the kept schemas. All references are local. Ignore $schema, title, description, default and numeric format hints.
    protected static void Check(string name, JsonElement data)
    {
        var root = Schemas[name];
        Assert.True(Matches(root, data), $"Invalid {name} row {data}");

        bool Matches(JsonElement rule, JsonElement value)
        {
            bool Match(JsonElement branch) => Matches(branch, value);
            bool Is(JsonElement type) => type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Any(Is) : type.GetString() switch
            {
                "object" => value.ValueKind == JsonValueKind.Object,
                "array" => value.ValueKind == JsonValueKind.Array,
                "string" => value.ValueKind == JsonValueKind.String,
                "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "null" => value.ValueKind == JsonValueKind.Null,
                "number" => value.ValueKind == JsonValueKind.Number,
                "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
                _ => throw new InvalidDataException(type.GetRawText())
            };

            if (rule.ValueKind != JsonValueKind.Object) return rule.GetBoolean();
            if (rule.Optional("$ref") is { } path) return Match(root.GetProperty("definitions").GetProperty(path.Split('/')[^1]));
            if (rule.TryGetProperty("type", out var type) && !Is(type)) return false;
            if (rule.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(x => JsonElement.DeepEquals(x, value))) return false;
            if (rule.TryGetProperty("const", out var fixedValue) && !JsonElement.DeepEquals(fixedValue, value)) return false;
            if (rule.TryGetProperty("oneOf", out var one) && one.EnumerateArray().Count(Match) != 1) return false;
            if (rule.TryGetProperty("anyOf", out var any) && !any.EnumerateArray().Any(Match)) return false;
            if (rule.TryGetProperty("allOf", out var all) && !all.EnumerateArray().All(Match)) return false;
            if (value.ValueKind == JsonValueKind.String && rule.TryGetProperty("minLength", out var length))
                return value.GetString()!.Length >= length.GetInt32();
            if (value.ValueKind == JsonValueKind.Number && rule.TryGetProperty("minimum", out var min))
                return value.GetDecimal() >= min.GetDecimal();
            if (value.ValueKind == JsonValueKind.Array && rule.TryGetProperty("items", out var items))
                return value.EnumerateArray().All(item => Matches(items, item));
            if (value.ValueKind != JsonValueKind.Object) return true;
            if (rule.TryGetProperty("required", out var keys) && keys.EnumerateArray().Any(k => !value.TryGetProperty(k.GetString()!, out _)))
                return false;
            var properties = rule.Field("properties");
            foreach (var field in value.EnumerateObject())
            {
                var child = properties.Field(field.Name);
                if (child.ValueKind == JsonValueKind.Undefined && !rule.TryGetProperty("additionalProperties", out child)) continue;
                if (!Matches(child, field.Value)) return false;
            }
            return true;
        }
    }

    static readonly ILookup<string, string> Methods = new[] { "ServerNotification", "ServerRequest", "ClientRequest" }
        .SelectMany(name => Schemas[name].GetProperty("oneOf").EnumerateArray())
        .Select(x => x.GetProperty("properties"))
        .Where(x => x.TryGetProperty("params", out var p) && p.TryGetProperty("$ref", out _))
        .ToLookup(x => x.GetProperty("params").GetProperty("$ref").GetString()!,
            x => x.GetProperty("method").GetProperty("enum")[0].GetString()!);

    protected static string Event(string type, object fields, object? id = null)
    {
        var method = Methods["#/definitions/" + type].Single();
        var frame = id is null ? JsonSerializer.SerializeToElement(new { method, @params = fields })
            : JsonSerializer.SerializeToElement(new { id, method, @params = fields });
        Check(id is null ? "ServerNotification" : "ServerRequest", frame);
        return frame.GetRawText();
    }

    protected static JsonElement Request(Reading read, string type)
    {
        var line = JsonElement.Parse(read.Lines.Last());
        Assert.Equal(Methods["#/definitions/" + type].Single(), line.GetProperty("method").GetString());
        Check("ClientRequest", line);
        return line.GetProperty("params");
    }

    protected static JsonElement Answer(Reading read, string type)
    {
        var reply = JsonElement.Parse(Assert.Single(read.Lines));
        Check(type, reply.GetProperty("result"));
        return reply;
    }

    protected static string ReplyLine(JsonElement request, object result)
    {
        var method = request.Name("method");
        Check(method switch
        {
            "initialize" => "InitializeResponse",
            "config/read" => "ConfigReadResponse",
            "thread/start" or "thread/resume" => "ThreadStartResponse", // Shared thread and effective settings.
            "mcpServerStatus/list" => "ListMcpServerStatusResponse",
            "account/rateLimits/read" => "GetAccountRateLimitsResponse",
            "turn/start" => "TurnStartResponse",
            _ => throw new InvalidOperationException(method)
        }, JsonSerializer.SerializeToElement(result));
        return JsonSerializer.Serialize(new { id = request.GetProperty("id"), result });
    }

    protected static Reading Reply(Reading request, object result) =>
        Codec.Read(request.State, ReplyLine(JsonElement.Parse(request.Lines.Last()), result));

    protected static Reading RawReply(Reading request, object result) => Codec.Read(request.State,
        JsonSerializer.Serialize(new { id = JsonElement.Parse(request.Lines.Last()).GetProperty("id"), result }));

    protected static readonly RunStart Start = new("session", 4, new("codex", "requested", "high"), Harness.Full,
        ImmutableSortedDictionary<string, RunDoor>.Empty.Add("hand.back", new("return", "Finish", "result"))
            .Add("hand_back", new("send", "Send", "input")), [], "seed", null, "/work",
        ImmutableSortedDictionary<string, string>.Empty.Add("codex_home", "/cast").Add("PATH", "given"));
    protected static readonly Launch Launching = Launch.For(Start, new Dictionary<string, string> { ["SystemRoot"] = "required", ["Path"] = "base" });

    protected static Reading Initialized(Launch? launch = null, string os = "windows") => Reply(Codec.Open(launch ?? Launching, "tree"),
        new { codexHome = "/cast", platformFamily = os == "windows" ? "windows" : "unix", platformOs = os, userAgent = "codex" });
    protected static object Layer(object name, object? config = null, string? disabledReason = null) =>
        new { name, config = config ?? new { }, version = "1", disabledReason };
    protected static Reading Config(object config, params object[] layers) =>
        Reply(Initialized(), new { config, origins = new { }, layers });
    protected static Reading Checked(string? level = "elevated", Launch? launch = null, string os = "windows")
    {
        object config = level is null ? new { } : new { windows = new { sandbox = level } };
        object[] layers = [Layer(new { type = "user", file = "/cast/config.toml" }), Layer(new { type = "project", dotCodexFolder = "/work/.codex" })];
        var folders = Reply(Initialized(launch, os), new { config, origins = new { }, layers });
        return Codec.Rules(folders.State, folders.RuleFolders.ToDictionary(f => f, _ => Array.Empty<string>()));
    }

    protected static readonly object Policy = new
    {
        granular = new { sandbox_approval = true, rules = true, request_permissions = false, mcp_elicitations = false, skill_approval = false }
    };
    protected const string threadId = "thread", turnId = "turn";

    internal static string Tier(string model, string? effort, object? activePermissionProfile = null) =>
        Event("ThreadSettingsUpdatedNotification", new { threadId,
            threadSettings = new { model, effort, modelProvider = "provider", cwd = "/work", approvalPolicy = Policy,
                activePermissionProfile, approvalsReviewer = "user", sandboxPolicy = new { type = "readOnly" },
                collaborationMode = new { mode = "default", settings = new { model } } } });
    protected static Reading Thread(Reading start, string reviewer = "user", object? policy = null, string sandbox = "readOnly",
        string cwd = "/work", string threadCwd = "/work", object? profile = null, params string[] sources) =>
        Reply(start, ThreadResult(reviewer, policy, sandbox, cwd, threadCwd, profile, sources));

    protected static object ThreadResult(string reviewer, object? policy, string sandbox, string cwd, string threadCwd, object? profile,
        string[] sources, params object[] turns) => new
    {
        model = "actual", reasoningEffort = "medium", modelProvider = "provider", cwd, approvalPolicy = policy ?? Policy,
        approvalsReviewer = reviewer, sandbox = new { type = sandbox }, activePermissionProfile = profile, instructionSources = sources,
        thread = new
        {
            id = threadId, sessionId = "s", cliVersion = "0.177.4", createdAt = 1, updatedAt = 2, cwd = threadCwd, ephemeral = false,
            modelProvider = "provider", preview = "", projectId = (string?)null, source = "appServer", status = new { type = "idle" }, turns
        }
    };
    protected static Reading Open(string? level = "elevated", Launch? launch = null, string os = "windows") =>
        Reply(Thread(Checked(level, launch, os)), new { data = Array.Empty<object>() });

    // Turn summaries are deliberately populated.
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
