using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Driver.Claude.Tests;

static partial class Recordings
{
    public static IEnumerable<Recording> Captured(string folder) =>
        Directory.EnumerateFiles(folder, "*.json").SelectMany(path => CaptureSet.Load(path).Runs);

    public static readonly Recording FirstLimit = CaptureSet.Load(Path.Combine(AppContext.BaseDirectory, "Captures",
        "7617d79d-2e2a-4da7-854c-3eb5c0deb058.json")).Runs.Single();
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
