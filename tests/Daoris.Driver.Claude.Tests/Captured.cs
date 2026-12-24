using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime;

namespace Daoris.Driver.Claude.Tests;

static partial class Recordings
{
    /// <summary>Where a tape takes whatever the driver says next, for the test to judge.</summary>
    public static readonly Line Anything = new(Side.In, "*", "inferred");

    public static IEnumerable<Recording> Captured(string folder) =>
        Directory.EnumerateFiles(folder, "*.json").SelectMany(path => CaptureSet.Load(path).Runs).Select(Offering);

    static readonly RunDoor HandBack = RunDoor.Of("hand_back", new("act.hand_back@1", Configuration.DoorIs.Tool, Configuration.Cell.Allow));

    /// <summary>A capture as the driver plays it now. What the program said stays as captured. The list of doors is Daoris's own answer, so hand_back
    /// is expected as it is offered today. The first message on the original tape predates the label between history and a new message.</summary>
    static Recording Offering(Recording tape) => tape with { Lines = [.. tape.Lines.Select(Offering)] };

    static Line Offering(Line line)
    {
        if (line.Side != Side.In || JsonNode.Parse(line.Wire) is not { } frame) return line;
        if (frame["type"]?.ToString() == "user" && frame["message"]?["content"]?.ToString().Split("\n\n", 2) is [var seed, var prompt]
            && seed.StartsWith("Remember the word violet.", StringComparison.Ordinal) && prompt.StartsWith("Use Write", StringComparison.Ordinal))
        {
            var input = new Entry(1, Entry.Message, prompt, From: Runtime.Protocol.RuntimeProtocol.Person);
            frame["message"]!["content"] = input.AfterPlain(seed);
            return line with { Wire = frame.ToJsonString() };
        }
        if (frame["response"]?["response"]?["mcp_response"]?["result"]?["tools"] is not JsonArray tools) return line;
        foreach (var tool in tools.Where(tool => tool!["name"]!.ToString() == "hand_back"))
            (tool!["description"], tool["inputSchema"]) = (HandBack.Description, JsonSerializer.SerializeToNode(HandBack.InputSchema));
        return line with { Wire = frame.ToJsonString() };
    }

    public static readonly Recording FirstLimit = Offering(CaptureSet.Load(Path.Combine(AppContext.BaseDirectory, "Captures",
        "7617d79d-2e2a-4da7-854c-3eb5c0deb058.json")).Runs.Single());
    static Line CapturedLine(int number) => FirstLimit.Lines[number - 1];
    public static readonly Line Initialize = CapturedLine(1);
    public static readonly Line[] McpInitialize = [CapturedLine(2), CapturedLine(3)];
    public static readonly Line Ready = CapturedLine(4);
    public static readonly JsonElement FirstInput = JsonElement.Parse(CapturedLine(5).Wire);
    public static readonly Line[] Initialized = [CapturedLine(6), CapturedLine(7)];
    public static readonly Line List = CapturedLine(9);
    public static readonly Line Doors = CapturedLine(10);
    public static readonly Line Inventory = CapturedLine(12);
    public static readonly string[] TurnStarters = FirstLimit.Arguments[Array.IndexOf(FirstLimit.Arguments, "--disallowedTools") + 1].Split(',');
    public static readonly Line Requesting = CapturedLine(13);
    public static readonly Line Rejected = CapturedLine(14);
    public static readonly Line Synthetic = CapturedLine(15);
    public static readonly Line ApiError = CapturedLine(16);
    public static readonly Line LimitExit = CapturedLine(18);
    public static readonly Line[] Handshake = [Initialize, .. McpInitialize, Ready];
    public static readonly DateTimeOffset ClaudeReset = DateTimeOffset.FromUnixTimeSeconds(1797660000);

    public static Replay LimitedClaude()
    {
        var input = JsonNode.Parse(FirstInput.GetRawText())!;
        input["message"]!["content"] = "[instructions]\n\n\ngo";
        var lines = FirstLimit.Lines.ToArray();
        lines[4] = lines[4] with { Wire = input.ToJsonString() };
        return new Replay(FirstLimit with { Lines = lines });
    }
}
