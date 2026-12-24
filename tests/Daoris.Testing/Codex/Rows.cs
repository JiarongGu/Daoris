using System.Text.Json;
using Xunit;

namespace Daoris.Testing;

// Validate complete synthetic frames, including nested items, against the CLI version in Schema/VERSION.
public abstract class CodexRows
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
            if (rule.TryGetProperty("$ref", out var reference)) return Match(root.GetProperty("definitions").GetProperty(reference.GetString()!.Split('/')[^1]));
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
            rule.TryGetProperty("properties", out var properties);
            foreach (var field in value.EnumerateObject())
            {
                JsonElement child = default;
                if (properties.ValueKind == JsonValueKind.Object) properties.TryGetProperty(field.Name, out child);
                if (child.ValueKind == JsonValueKind.Undefined && !rule.TryGetProperty("additionalProperties", out child)) continue;
                if (!Matches(child, field.Value)) return false;
            }
            return true;
        }
    }

    protected static readonly ILookup<string, string> Methods = new[] { "ServerNotification", "ServerRequest", "ClientRequest" }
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

    protected static string ReplyLine(JsonElement request, object result)
    {
        var method = request.GetProperty("method").GetString();
        Check(method switch
        {
            "initialize" => "InitializeResponse",
            "config/read" => "ConfigReadResponse",
            "skills/list" => "SkillsListResponse",
            "skills/extraRoots/set" => "SkillsExtraRootsSetResponse",
            "thread/start" or "thread/resume" => "ThreadStartResponse", // Shared thread and effective settings.
            "mcpServerStatus/list" => "ListMcpServerStatusResponse",
            "account/rateLimits/read" => "GetAccountRateLimitsResponse",
            "turn/start" => "TurnStartResponse",
            _ => throw new InvalidOperationException(method)
        }, JsonSerializer.SerializeToElement(result));
        return JsonSerializer.Serialize(new { id = request.GetProperty("id"), result });
    }

    protected static object Layer(object name, object? config = null, string? disabledReason = null) =>
        new { name, config = config ?? new { }, version = "1", disabledReason };

    protected static readonly object Policy = new
    {
        granular = new { sandbox_approval = true, rules = true, request_permissions = false, mcp_elicitations = false, skill_approval = false }
    };
    protected const string threadId = "thread", turnId = "turn";

    public static string Tier(string model, string? effort, object? activePermissionProfile = null) =>
        Event("ThreadSettingsUpdatedNotification", new { threadId,
            threadSettings = new { model, effort, modelProvider = "provider", cwd = "/work", approvalPolicy = Policy,
                activePermissionProfile, approvalsReviewer = "user", sandboxPolicy = new { type = "readOnly" },
                collaborationMode = new { mode = "default", settings = new { model } } } });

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

    // Turn summaries are deliberately populated.
    protected static object WireTurn(string status, object? error = null, string id = turnId) =>
        new { id, status, error, items = new[] { new { type = "agentMessage", id = "old", text = "already delivered" } } };

    protected static object Failure(object code) => new { message = "failed", codexErrorInfo = code };
}
