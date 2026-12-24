using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Driver.Codex.Tests;

public abstract class Rows : Testing.CodexRows
{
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

    protected static Reading Reply(Reading request, object result) =>
        Codec.Read(request.State, ReplyLine(JsonElement.Parse(request.Lines.Last()), result));

    protected static Reading RawReply(Reading request, object result) => Codec.Read(request.State,
        JsonSerializer.Serialize(new { id = JsonElement.Parse(request.Lines.Last()).GetProperty("id"), result }));

    protected internal static readonly RunStart Start = new("session", 4, new("codex", "requested", "medium"), OwnRules.Free,
        ImmutableSortedDictionary<string, RunDoor>.Empty.Add("hand.back", new("return", "Finish", "result"))
            .Add("hand_back", new("send", "Send", "input")), [], "seed", null, "/work",
        ImmutableSortedDictionary<string, string>.Empty.Add("codex_home", "/cast").Add("PATH", "given"));
    protected static readonly ProgramEnvironment Required =
        new(new Dictionary<string, string> { ["SystemRoot"] = "required", ["Path"] = "base" }, StringComparison.OrdinalIgnoreCase);
    protected static readonly Launch Launching = Launch.For(Start, Required);

    protected static Reading Initialized(Launch? launch = null, string os = "windows") => Reply(Codec.Open(launch ?? Launching, "tree"),
        new { codexHome = "/cast", platformFamily = os == "windows" ? "windows" : "unix", platformOs = os, userAgent = "codex" });
    protected static Reading Config(object config, params object[] layers) =>
        Reply(Initialized(), new { config, origins = new { }, layers });
    protected static Reading Checked(string? level = "elevated", Launch? launch = null, string os = "windows")
    {
        object config = level is null ? new { } : new { windows = new { sandbox = level } };
        object[] layers = [Layer(new { type = "user", file = "/cast/config.toml" }), Layer(new { type = "project", dotCodexFolder = "/work/.codex" })];
        return Listed(Ruled(Reply(Initialized(launch, os), new { config, origins = new { }, layers })));
    }

    /// <summary>Every folder of command rules read, with nothing in any.</summary>
    protected static Reading Ruled(Reading folders) => Codec.Rules(folders.State, folders.RuleFolders.ToDictionary(f => f, _ => Array.Empty<string>()));

    /// <summary>The skills Codex found, by name, place and scope.</summary>
    protected static Reading Listed(Reading ruled, params (string Name, string Path, string Scope)[] skills) => Reply(ruled, new
    {
        data = new[] { new { cwd = "/work", errors = Array.Empty<object>(),
            skills = skills.Select(s => new { name = s.Name, path = s.Path, scope = s.Scope, enabled = true, description = "" }) } }
    });

    protected static Reading Thread(Reading start, string reviewer = "user", object? policy = null, string sandbox = "readOnly",
        string cwd = "/work", string threadCwd = "/work", object? profile = null, params string[] sources) =>
        Reply(start, ThreadResult(reviewer, policy, sandbox, cwd, threadCwd, profile, sources));

    protected static Reading Open(string? level = "elevated", Launch? launch = null, string os = "windows") =>
        Reply(Thread(Checked(level, launch, os)), new { data = Array.Empty<object>() });

    protected static Reading Begin(Protocol? prior = null, int number = 7, string id = turnId) =>
        Reply(Codec.Turn(prior ?? Open().State, number, new(number, Entry.Message, "go", From: RuntimeProtocol.Person), "client"), new { turn = WireTurn("inProgress", id: id) });
    protected static Reading End(Protocol state, string status = "completed", object? error = null, string id = turnId) =>
        Codec.Read(state, Event("TurnCompletedNotification", new { threadId, turn = WireTurn(status, error, id) }));

    protected static Reading Item(Protocol state, object item, bool start = false) => Codec.Read(state, start
        ? Event("ItemStartedNotification", new { threadId, turnId, item, startedAtMs = 1 })
        : Event("ItemCompletedNotification", new { threadId, turnId, item, completedAtMs = 2 }));
}
