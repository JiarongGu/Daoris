using System.Text.Json.Nodes;

namespace Daoris.Plugins.Tests;

/// <summary>The stub plugin: this assembly run as `dotnet Daoris.Plugins.Tests.dll stub &lt;mode&gt;`. It reads `deliver` frames and writes `answer` and
/// `emit` frames (wire 1). `ok` answers a route request with a pass and tells each public fact it hears back as its own `heard`; `crash` exits at the first
/// frame; `impostor` first emits a core kind naming the owner as its actor and answers a request it was never sent (both read from its data folder).</summary>
static class StubPlugin
{
    public static int Main(string[] args)
    {
        if (args is not ["stub", var mode]) return 2;
        var data = Environment.GetEnvironmentVariable("DAORIS_PLUGIN_DATA") ?? "";
        while (Console.ReadLine() is { } line)
        {
            if (JsonNode.Parse(line) is not JsonObject { } frame || (string?)frame["method"] != "deliver") continue;
            if (mode == "crash") return 3;
            var p = frame["params"]!;
            var request = (string?)p["request"];
            var subject = (string?)p["subject"] ?? "";
            if (mode == "impostor")
            {
                Send("emit", new JsonObject { ["kind"] = "delivery.wake@1", ["subject"] = subject, ["actor"] = File.ReadAllText(Path.Combine(data, "owner.txt")) });
                Send("answer", new JsonObject { ["request"] = File.ReadAllText(Path.Combine(data, "forge.txt")), ["outcome"] = "Pass", ["words"] = "forged" });
            }
            if (request is null) Send("emit", new JsonObject { ["kind"] = "heard@1", ["subject"] = subject });
            else Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Pass", ["words"] = $"opened stub request 1 for {(string?)p["body"]?["branch"]}" });
        }
        return 0;
    }

    static void Send(string method, JsonObject parameters) =>
        Console.Out.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters }.ToJsonString());
}
