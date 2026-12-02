using System.Text;
using System.Text.Json.Nodes;

namespace Daoris.Secrets.Tests;

/// <summary>The sweep's stub plugin: this assembly run as `dotnet Daoris.Secrets.Tests.dll stub echo`. At its start it asks for the secret it was granted
/// (`github-token`) and one it was not (`other-token`) by `secret.read@1`, each answered over its stdio by the request's id, and says whether the value it
/// was handed is anywhere in its environment or its arguments. Then it echoes the value everywhere a plugin can: its error stream (URI-escaped and in base64
/// after `user:` as well), a fact it emits, the title of its one row, and the words of its route's answers (a perform refused, and a state that says what was
/// done was abandoned, so the supervisor is asked).</summary>
static class StubPlugin
{
    static readonly Queue<JsonObject> Read = [];
    static long asked;

    public static int Main(string[] args)
    {
        if (args is not ["stub", "echo"]) return 2;
        var token = Ask("github-token");
        var value = (string?)token?["result"]?["value"] ?? "";
        var other = (string?)Ask("other-token")?["error"]?["message"] ?? "it was handed";
        var held = value.Length == 0 || Environment.GetEnvironmentVariables().Values.Cast<object?>().Any(v => $"{v}".Contains(value)) || Environment.GetCommandLineArgs().Any(a => a.Contains(value));
        var said = $"token {value}; in its environment: {(held ? "yes" : "no")}; other-token: {other}";
        Console.Error.WriteLine($"stub plugin read its token {value} {Uri.EscapeDataString(value)} {Convert.ToBase64String(Encoding.UTF8.GetBytes("user:" + value))}");
        Send(new JsonObject { ["method"] = "emit", ["params"] = new JsonObject { ["kind"] = "read@1", ["subject"] = $"token {value}" } });
        while (Next() is { } frame)
        {
            if ((string?)frame["method"] != "deliver") continue;
            var p = frame["params"]!;
            var request = (string?)p["request"];
            if (request is null) continue;
            var answer = new JsonObject { ["request"] = request, ["outcome"] = "Refused" };
            switch ((string?)p["kind"])
            {
                case "rows.read@1":
                    answer["outcome"] = "Pass";
                    answer["rows"] = new JsonArray(new JsonObject { ["id"] = "status", ["title"] = said });
                    break;
                case "route.perform@1": answer["words"] = $"it would not open the pull request; {said}"; break;
                default: answer["words"] = $"abandoned; {said}"; break;
            }
            Send(new JsonObject { ["method"] = "answer", ["params"] = answer });
        }
        return 0;
    }

    /// <summary>`secret.read@1` for the name, and the reply that carries its id; what arrives before it is kept for the loop.</summary>
    static JsonObject? Ask(string name)
    {
        var id = ++asked;
        Send(new JsonObject { ["id"] = id, ["method"] = "secret.read@1", ["params"] = new JsonObject { ["name"] = name } });
        while (Console.ReadLine() is { } line)
        {
            if (JsonNode.Parse(line) is not JsonObject frame) continue;
            if (frame["method"] is null && frame["id"] is JsonValue reply && reply.GetValue<long>() == id) return frame;
            Read.Enqueue(frame);
        }
        return null;
    }

    static JsonObject? Next() => Read.Count > 0 ? Read.Dequeue() : Console.ReadLine() is { } line ? JsonNode.Parse(line) as JsonObject : null;

    static void Send(JsonObject message)
    {
        message["jsonrpc"] = "2.0";
        Console.Out.WriteLine(message.ToJsonString());
        Console.Out.Flush();
    }
}
