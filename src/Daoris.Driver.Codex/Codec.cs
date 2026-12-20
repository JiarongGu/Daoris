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
    bool turnReply;
    TurnState Current
    {
        get => state.Turn ?? throw new Broken("unsolicited turn");
        set => state = state with { Turn = value };
    }

    Reading Finish() => new(state, reports.ToImmutable(), lines.ToImmutable());
    internal static string Call(string method, object? data, string? id = null) => JsonSerializer.Serialize(new { id = id ?? method, method, @params = data });
    static string Error(JsonElement id, int code) => JsonSerializer.Serialize(new { id, error = new { code, message = "unsupported or invalid request" } });
    static Reading Stop(Protocol state, string why, string? raw = null) =>
        new(state with { Stage = Stage.Ended }, raw is null ? [new RunEnded(why)] : [new Malformed(raw), new RunEnded(why)], []);

    public static Reading Open(Launch launch, string tree) => new(new(launch, tree), [], [Initialize]);
    internal static readonly string Initialize = Call("initialize", new
    {
        clientInfo = new { name = "daoris", title = "Daoris", version = "1" }, capabilities = new { experimentalApi = true }
    });

    /// <summary>One entry per requested directory, containing the text of every *.rules file. Missing means unreadable.</summary>
    public static Reading Rules(Protocol state, IReadOnlyDictionary<string, string[]> files) =>
        Rules(state, Home.Clear(state.RuleFolders, files));

    internal static Reading Rules(Protocol state, bool clear)
    {
        if (state.Stage != Stage.Rules) throw new InvalidOperationException("no rules check outstanding");
        if (!clear) return Stop(state, "unverified exec policy or allow rule");
        var launch = state.Launch;
        return new(state with { Stage = Stage.Thread, Thread = launch.ResumeThread }, [],
            [Call(launch.ThreadMethod, launch.ThreadSettings(launch.ResumeThread))]);
    }

    public static Reading Turn(Protocol state, int number, Entry input, string clientId)
    {
        if (state.Stage != Stage.Ready || state.Turn != null) throw new InvalidOperationException("not ready for a turn");
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        var start = state.Launch.Start;
        var text = state.First && start.Plain is { Length: > 0 } seed ? seed + "\n\n" + input.Text : input.Text;
        var line = Call("turn/start", new
        {
            threadId = state.Thread, clientUserMessageId = clientId, input = new[] { new { type = "text", text } }
        }, $"turn:{number}");
        return new(state with { Turn = new(number, clientId), AwaitingEndedTurnId = false }, [], [line]);
    }

    public static Reading Say(Protocol state, int number, Entry message, string clientId)
    {
        if (state.Stage != Stage.Ready || state.Turn is not { Accepted: true, InterruptRequested: false, Id: { } expected } turn
            || turn.Number != number) return new(state, [new SayNotTaken(message.N)], []);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        var id = $"steer:{number}:{message.N}";
        var line = Call("turn/steer", new
        {
            threadId = state.Thread, expectedTurnId = expected, clientUserMessageId = clientId,
            input = new[] { new { type = "text", text = message.Text } }
        }, id);
        return new(state with
        {
            Steering = state.Steering.Add(id, new(expected, message.N)),
            Turn = turn with { SteerClients = turn.SteerClients.Add(clientId) },
        }, [], [line]);
    }

    Reading SteerReply(string id, Steer sent, JsonElement frame)
    {
        state = state with { Steering = state.Steering.Remove(id) };
        var accepted = frame.Field("result").Field("turnId") is { ValueKind: JsonValueKind.String } target
            && target.GetString() == sent.TurnId && !frame.TryGetProperty("error", out _);
        var error = frame.Field("error");
        if (!accepted && (frame.TryGetProperty("result", out _) || error.Field("code") is not { ValueKind: JsonValueKind.Number } code
            || !code.TryGetInt64(out _) || error.Field("message").ValueKind != JsonValueKind.String)) return Finish();
        reports.Add(accepted ? new SayTaken(sent.Entry) : new SayNotTaken(sent.Entry));
        return Finish();
    }

    public static Reading Interrupt(Protocol state, int? number)
    {
        if (state.Stage != Stage.Ready || state.Turn is not { InterruptRequested: false } turn || number != null && number != turn.Number)
            return new(state, [], []);
        var codec = new Codec(state) { Current = turn with { InterruptRequested = true } };
        if (turn.Accepted) codec.SendInterrupt();
        return codec.Finish();
    }

    void SendInterrupt()
    {
        var id = $"interrupt:{Current.Number}";
        state = state with { Interrupts = state.Interrupts.Add(id) };
        lines.Add(Call("turn/interrupt", new { threadId = state.Thread, turnId = Current.Id }, id));
    }

    public static Reading Read(Protocol state, string? line) => Read(state, line, draining: false);

    internal static Reading Read(Protocol state, string? line, bool draining)
    {
        if (!draining && state.Stage == Stage.Ended) return new(state, [], []);
        var codec = new Codec(state);
        if (line is null)
        {
            codec.Flush();
            return new(state with { Stage = Stage.Ended }, codec.reports.ToImmutable(), [], EndOfStream: true);
        }
        try
        {
            var frame = JsonElement.Parse(line);
            if (!frame.Has("method")) return codec.Reply(frame, draining);
            if (draining) return codec.Finish();
            // Every approval request the schema names, listed here or not, breaks the reader's launch policy.
            if (frame.Has("id") && state.Launch.Start.ReadOnly && Approvals.Contains(frame.Name("method")))
                return Stop(state, "Unexpected approval in a read-only thread.", line);
            // A method this codec does not know is recorded and changes nothing, before any launch, thread or turn check.
            // A server request of one is still answered once, with an error, so the provider never waits on it.
            var unknown = !(frame.Has("id") ? RequestMethods : Methods).Contains(frame.Name("method"));
            if (unknown && !frame.Has("id")) return new(state, [new Malformed(line)], []);
            if (frame.Has("id"))
            {
                var rpc = RpcId(frame.GetProperty("id"));
                var key = JsonSerializer.Serialize(rpc);
                if (state.Requests.Contains(key)) return codec.Finish();
                if (unknown) return new(state with { Requests = state.Requests.Add(key) }, [new Malformed(line)], [Error(rpc, -32601)]);
                // Reserve even an invalid call's id. Its error is its one answer.
                codec.state = state = state with { Requests = state.Requests.Add(key) };
                codec.request = rpc;
            }
            codec.Receive(frame.Name("method"), frame.GetProperty("params"), line);
            return codec.Finish();
        }
        catch (Broken e) when (codec.openingReply && state.Stage == Stage.Thread && state.Launch.ResumeThread != null)
        {
            return codec.Refuse(e.Message);
        }
        catch (Broken e) { return Stop(state, e.Message, line); }
        catch (Exception e) when (InvalidData(e))
        {
            if (draining) return codec.Finish();
            if (codec.openingReply) return Stop(state, $"invalid {state.Stage} reply", line);
            if (codec.turnReply) return codec.RejectTurn("invalid turn/start reply", line);
            return new(state, [new Malformed(line)], codec.request is { } id ? [Error(id, -32602)] : []);
        }
    }

    static bool InvalidData(Exception e) => e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentOutOfRangeException;

    void ReleaseTurn(bool missingId = false) => state = state with
    {
        // Carry the model for accounting only. A new turn needs its own tier evidence.
        LastModel = state.Model ?? state.LastModel, Model = null, Effort = null,
        Turn = null, EndedTurns = Current.Id is { } id ? state.EndedTurns.Add(id) : state.EndedTurns,
        AwaitingEndedTurnId = missingId && Current.Id == null
    };

    Reading RejectTurn(string why, string? raw = null)
    {
        if (raw != null) reports.Add(new Malformed(raw));
        reports.Add(TurnEnded.ProviderFailure(Current.Number, why));
        ReleaseTurn(missingId: raw != null);
        return Finish();
    }

    Reading Reply(JsonElement frame, bool draining)
    {
        var id = frame.Name("id");
        if (state.Steering.TryGetValue(id, out var sent)) return SteerReply(id, sent, frame);
        if (draining) return Finish();
        openingReply = (state.Stage, id) is (Stage.Initialize, "initialize") or (Stage.Config, "config/read")
            or (Stage.Mcp, "mcpServerStatus/list") || state.Stage == Stage.Thread && id == state.Launch.ThreadMethod;
        if (state.Stage != Stage.Ready && !openingReply) throw new JsonException();
        // A receipt can follow completion and even the next turn. Only turn/completed settles a successful interrupt.
        if (state.Interrupts.Contains(id))
        {
            if (frame.Has("error"))
            {
                var message = frame.GetProperty("error").Text("message");
                if (state.Turn is { } active && id == $"interrupt:{active.Number}") return Stop(state, message);
            }
            else if (frame.Field("result").ValueKind != JsonValueKind.Object) throw new JsonException();
            state = state with { Interrupts = state.Interrupts.Remove(id) };
            return Finish();
        }
        turnReply = state.Turn is { Accepted: false } turn && id == $"turn:{turn.Number}";
        if (frame.Has("error"))
        {
            var why = frame.GetProperty("error").Text("message");
            if (id == "account/rateLimits/read" && state.AwaitingLimits)
                return new(state with { AwaitingLimits = false }, [], []);
            if (turnReply) return RejectTurn(why);
            if (openingReply && id == "thread/resume") return Refuse(why);
            if (openingReply) return Stop(state, why);
            throw new JsonException();
        }
        var result = frame.GetProperty("result");
        var launch = state.Launch;
        switch (id)
        {
            case "initialize" when state.Stage == Stage.Initialize:
                var windows = result.Name("platformOs") == "windows";
                if (!Home.SameFolder(result.Name("codexHome"), launch.Environment[Launch.AccountHome], windows))
                    throw new Broken("unexpected account home");
                return new(state with { Stage = Stage.Config, Windows = windows }, [],
                    ["""{"method":"initialized"}""", Call("config/read", new { includeLayers = true, cwd = launch.Folder })]);
            case "config/read" when state.Stage == Stage.Config:
                var (level, folders) = Home.Inspect(launch, result, state.Windows);
                if (launch.ExpectedSandbox is { } expected && expected != (level ?? "")) return Refuse("changed sandbox");
                return new(state with { Stage = Stage.Rules, Sandbox = level, RuleFolders = folders }, [], []) { RuleFolders = folders };
            case "thread/start" or "thread/resume" when state.Stage == Stage.Thread:
                var started = result.GetProperty("thread");
                if (!Home.SameFolder(result.Name("cwd"), launch.Folder, state.Windows)
                    || !Home.SameFolder(started.Name("cwd"), launch.Folder, state.Windows))
                    throw new Broken("unexpected working directory");
                var thread = started.Name("id");
                if (state.Thread != null && state.Thread != thread) throw new Broken("foreign thread");
                Policy(result, "sandbox");
                if (result.TryGetProperty("instructionSources", out var sources) && sources.GetArrayLength() != 0)
                    throw new Broken("unexpected instructions");
                if (id == "thread/resume")
                {
                    var history = started.GetProperty("turns").EnumerateArray().Select(t => t.Name("id")).ToImmutableHashSet();
                    state = state with { EndedTurns = history, ReplayTurns = state.ReplayTurns == null ? null : history };
                }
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
            case var _ when turnReply:
                Bind(result.GetProperty("turn").Name("id"));
                if (Current.Reroute is { } model) Observe(model, state.Effort);
                state = state with { First = false, Turn = Current with { Accepted = true, Reroute = null } };
                if (Current.InterruptRequested) SendInterrupt();
                break;
            default: throw new JsonException();
        }
        return Finish();
    }

    Reading Refuse(string why) => new(state with { Stage = Stage.Ended }, [], []) { Refusal = why };

    void Bind(string id)
    {
        if (state.EndedTurns.Contains(id) || Current.Id is { } bound && id != bound) throw new Broken("foreign turn");
        Current = Current with { Id = id };
    }

    static JsonElement RpcId(JsonElement e) => e.ValueKind == JsonValueKind.String || e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out _)
        ? e : throw new JsonException();
}

internal sealed class Broken(string why) : Exception(why);
