using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex;

/// <summary>One transition owns its builders. A bad line cannot publish half a change or leave a server request hanging.</summary>
public sealed partial class Codec
{
    Codec(Protocol before) => state = before;

    Protocol state;
    readonly ImmutableArray<Report>.Builder reports = ImmutableArray.CreateBuilder<Report>();
    readonly ImmutableArray<string>.Builder lines = ImmutableArray.CreateBuilder<string>();
    JsonElement? request;
    bool openingReply;
    TurnState Current
    {
        get => state.Turn ?? throw new Broken("unsolicited turn");
        set => state = state with { Turn = value };
    }

    Reading Finish() => new(state, reports.ToImmutable(), lines.ToImmutable());
    static string Call(string id, object? data) => JsonSerializer.Serialize(new { id, method = id, @params = data });
    static string Error(JsonElement id, int code) => JsonSerializer.Serialize(new { id, error = new { code, message = "unsupported or invalid request" } });
    static Reading Stop(Protocol state, string why, string? raw = null) =>
        new(state with { Stage = Stage.Ended }, raw is null ? [new RunEnded(why)] : [new Malformed(raw), new RunEnded(why)], []);

    public static Reading Open(Launch launch, string tree) => new(new(launch, tree), [], [Call("initialize", new
    {
        clientInfo = new { name = "daoris", title = "Daoris", version = "1" }, capabilities = new { experimentalApi = true }
    })]);

    /// <summary>One entry per requested directory, containing the text of every *.rules file. Missing means unreadable.</summary>
    public static Reading Rules(Protocol state, IReadOnlyDictionary<string, string[]> files)
    {
        if (state.Stage != Stage.Rules) throw new InvalidOperationException("no rules check outstanding");
        if (!Home.Clear(state.RuleFolders, files)) return Stop(state, "unverified exec policy or allow rule");
        return new(state with { Stage = Stage.Thread }, [], [Call("thread/start", state.Launch.ThreadSettings())]);
    }

    public static Reading Turn(Protocol state, int number, Entry input, string clientId)
    {
        if (state.Stage != Stage.Ready || state.Turn != null) throw new InvalidOperationException("not ready for a turn");
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        var start = state.Launch.Start;
        var text = state.First && start.Plain is { Length: > 0 } seed ? seed + "\n\n" + input.Text : input.Text;
        var line = JsonSerializer.Serialize(new
        {
            id = $"turn:{number}", method = "turn/start", @params = new
            {
                threadId = state.Thread, clientUserMessageId = clientId, effort = start.Cast.Effort, input = new[] { new { type = "text", text } }
            }
        });
        return new(state with { Turn = new(number, clientId, state.Model!) }, [], [line]);
    }

    public static Reading Say(Protocol state, Entry message) => new(state, [new SayNotTaken(message.N)], []);

    public static Reading Read(Protocol state, string? line)
    {
        if (state.Stage == Stage.Ended) return new(state, [], []);
        var codec = new Codec(state);
        if (line is null)
        {
            codec.Flush();
            return new(state with { Stage = Stage.Ended }, codec.reports.ToImmutable(), [], EndOfStream: true);
        }
        try
        {
            var frame = JsonElement.Parse(line);
            if (!frame.Has("method")) return codec.Reply(frame);
            if (frame.Has("id")) codec.request = frame.GetProperty("id").RpcId();
            codec.Receive(frame.Name("method"), frame.GetProperty("params"), line);
            return codec.Finish();
        }
        catch (Broken e) { return Stop(state, e.Message, line); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentOutOfRangeException)
        {
            if (codec.openingReply) return Stop(state, $"invalid {state.Stage} reply", line);
            return new(state, [new Malformed(line)], codec.request is { } id ? [Error(id, -32602)] : []);
        }
    }

    Reading Reply(JsonElement frame)
    {
        var id = frame.Name("id");
        openingReply = (state.Stage, id) is (Stage.Initialize, "initialize") or (Stage.Config, "config/read")
            or (Stage.Thread, "thread/start") or (Stage.Mcp, "mcpServerStatus/list");
        if (state.Stage != Stage.Ready && !openingReply) throw new JsonException();
        if (frame.Has("error"))
        {
            var why = frame.GetProperty("error").Text("message");
            if (id == "account/rateLimits/read" && state.AwaitingLimits)
                return new(state with { AwaitingLimits = false }, [], []);
            if (state.Turn is { Accepted: false } t && id == $"turn:{t.Number}")
                return new(state with { Turn = null }, [TurnEnded.ProviderFailure(t.Number, why)], []);
            if (openingReply) return Stop(state, why);
            throw new JsonException();
        }
        var result = frame.GetProperty("result");
        var launch = state.Launch;
        switch (id)
        {
            case "initialize" when state.Stage == Stage.Initialize:
                if (!StringComparer.OrdinalIgnoreCase.Equals(Home.PathKey(result.Name("codexHome")), Home.PathKey(launch.Environment["CODEX_HOME"])))
                    throw new Broken("unexpected account home");
                return new(state with { Stage = Stage.Config }, [],
                    ["""{"method":"initialized"}""", Call("config/read", new { includeLayers = true, cwd = launch.Folder })]);
            case "config/read" when state.Stage == Stage.Config:
                var (level, folders) = Home.Inspect(launch, result);
                return new(state with { Stage = Stage.Rules, Sandbox = level, RuleFolders = folders }, [], []) { RuleFolders = folders };
            case "thread/start" when state.Stage == Stage.Thread:
                var thread = result.GetProperty("thread").Name("id");
                if (state.Thread != null && state.Thread != thread) throw new Broken("foreign thread");
                Policy(result, "sandbox");
                if (result.GetProperty("instructionSources").GetArrayLength() != 0) throw new Broken("unexpected instructions");
                return new(state with { Stage = Stage.Mcp, Thread = thread, Model = result.Name("model"), Effort = result.Optional("reasoningEffort") },
                    [], [Call("mcpServerStatus/list", new { threadId = thread })]);
            case "mcpServerStatus/list" when state.Stage == Stage.Mcp:
                if (result.GetProperty("data").GetArrayLength() != 0 || result.Has("nextCursor")) throw new Broken("unexpected MCP registration");
                return new(state with { Stage = Stage.Ready, AwaitingLimits = true },
                    [new Ready(launch.Mark(state.Thread!, state.Sandbox), state.Tree, WindowsSandbox: state.Sandbox)],
                    [Call("account/rateLimits/read", null)]);
            case "account/rateLimits/read" when state.AwaitingLimits:
                state = state with { AwaitingLimits = false };
                Quotas(result);
                break;
            case var _ when state.Turn is { Accepted: false } turn && id == $"turn:{turn.Number}":
                Bind(result.GetProperty("turn").Name("id"));
                state = state with { First = false, Turn = Current with { Accepted = true } };
                break;
            default: throw new JsonException();
        }
        return Finish();
    }

    void Bind(string id)
    {
        if (Current.Id is { } bound && id != bound) throw new Broken("foreign turn");
        Current = Current with { Id = id };
    }
}

internal sealed class Broken(string why) : Exception(why);

internal static class Wire
{
    public static JsonElement Field(this JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v : default;
    public static bool Has(this JsonElement e, string key) => e.Field(key).ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
    public static bool Flag(this JsonElement e, string key) => e.Has(key) && e.GetProperty(key).GetBoolean();
    public static string Text(this JsonElement e, string key) => e.GetProperty(key).GetString() ?? throw new JsonException();
    public static string Name(this JsonElement e, string key) => e.Text(key) is { Length: > 0 } s ? s : throw new JsonException();
    public static string? Optional(this JsonElement e, string key) => e.Has(key) ? e.Name(key) : null;
    public static JsonElement RpcId(this JsonElement e) => e.ValueKind == JsonValueKind.String || e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out _)
        ? e : throw new JsonException();
}
