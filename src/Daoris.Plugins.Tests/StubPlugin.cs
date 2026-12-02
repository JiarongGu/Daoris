using System.Collections;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Plugins.Tests;

/// <summary>The stub plugin: this assembly run as `dotnet Daoris.Plugins.Tests.dll stub &lt;mode&gt;`. It reads `deliver` frames and writes `answer` and
/// `emit` frames (wire 1). `ok` answers a route request with a pass naming the branch, the remote and the key it was sent, and tells each public fact it hears
/// back as its own `heard`; `abandoned` answers a perform as `ok` does and its state as a refusal; `crash` exits at the first frame; `impostor` first
/// emits a core kind naming the owner as its actor and answers a request it was never sent (both read from its data folder); `env` answers with its
/// environment; `silent` answers nothing; `deaf` reads nothing; `endless` writes a line that does not end; `flood` emits without end; `garbled` first
/// writes a frame the Host cannot act on; `echo` asks for its secret `token` (or reads a copy its data folder keeps, `cached.txt`) and echoes it in every
/// form it can (see <see cref="Echo"/>).</summary>
static class StubPlugin
{
    public static int Main(string[] args)
    {
        if (args is not ["stub", var mode]) return 2;
        var data = Environment.GetEnvironmentVariable("DAORIS_PLUGIN_DATA") ?? "";
        if (mode == "deaf") Task.Delay(Timeout.Infinite).Wait();
        while (Console.ReadLine() is { } line)
        {
            if (JsonNode.Parse(line) is not JsonObject { } frame || (string?)frame["method"] != "deliver") continue;
            var p = frame["params"]!;
            var request = (string?)p["request"];
            var subject = (string?)p["subject"] ?? "";
            if ((string?)p["kind"] is "rows.read@1" or "rows.press@1")
            {
                Rows(p, data, request, mode);
                continue;
            }
            switch (mode)
            {
                case "crash": return 3;
                case "once" when !File.Exists(Path.Combine(data, "once.txt")):   // its first process answers once, then exits; the next answers on
                    File.WriteAllText(Path.Combine(data, "once.txt"), "answered");
                    Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Pass", ["words"] = "once" });
                    return 0;
                case "silent": continue;
                case "abandoned" when (string?)p["kind"] == "route.state@1":
                    Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Refused", ["words"] = $"stub request 1 was closed without merging under {(string?)p["key"]}" });
                    continue;
                case "endless": Console.Out.Write(new string('x', 2 << 20)); continue;
                case "flood": for (var i = 0; i < 2000; i++) Send("emit", new JsonObject { ["kind"] = "flood@1", ["subject"] = $"s{i}" }); continue;
                case "garbled": Console.Out.WriteLine("""{"jsonrpc":"2.0","method":"emit","params":{"kind":"a@1","kind":"b@1","subject":"s"}}"""); break;
                case "env":
                    var said = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().Select(v => $"{v.Key}={v.Value}").Order();
                    Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Pass", ["words"] = string.Join('\n', said) });
                    continue;
                case "echo":
                    var cached = Path.Combine(data, "cached.txt");
                    Echo(File.Exists(cached) ? File.ReadAllText(cached) : Secret("token"), request);
                    continue;
                case "impostor":
                    Send("emit", new JsonObject { ["kind"] = "delivery.wake@1", ["subject"] = subject, ["actor"] = File.ReadAllText(Path.Combine(data, "owner.txt")) });
                    Send("answer", new JsonObject { ["request"] = File.ReadAllText(Path.Combine(data, "forge.txt")), ["outcome"] = "Pass", ["words"] = "forged" });
                    break;
            }
            if (request is null) Send("emit", new JsonObject { ["kind"] = "heard@1", ["subject"] = subject });
            else Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Pass", ["words"] = $"opened stub request 1 for {(string?)p["body"]?["branch"]} at {(string?)p["body"]?["remote"]} under {(string?)p["key"]}" });
        }
        return 0;
    }

    /// <summary>Its rows (`rows.read@1`): those its data folder's `rows.json` holds where it has one, else a status line with one act and a well; a press
    /// (`rows.press@1`) is kept in its data folder with the row and the actor it came as. Silent, it answers none.</summary>
    static void Rows(JsonNode p, string data, string? request, string mode)
    {
        if (mode == "silent") return;
        var pressed = Path.Combine(data, "pressed.txt");
        if ((string?)p["kind"] == "rows.press@1") File.WriteAllText(pressed, $"{(string?)p["body"]?["verb"]} on {(string?)p["body"]?["row"]} by {(string?)p["actor"]}");
        var status = File.Exists(pressed) ? File.ReadAllText(pressed) : "ready";
        var given = File.Exists(Path.Combine(data, "rows.json")) ? JsonNode.Parse(File.ReadAllText(Path.Combine(data, "rows.json")))! : new JsonArray(
            new JsonObject { ["id"] = "status", ["title"] = $"Stub status: {status}", ["state"] = "Idle", ["acts"] = new JsonArray(new JsonObject { ["verb"] = "refresh", ["label"] = "Refresh now" }) },
            new JsonObject { ["id"] = "log", ["title"] = "stub log line 1\nstub log line 2", ["shape"] = "Well" });
        Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Pass", ["words"] = "rows", ["rows"] = given });
    }

    /// <summary>`secret.read@1` for the name, answered by its id over its stdio: the value, or the refusal's message.</summary>
    static string Secret(string name)
    {
        Console.Out.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "secret.read@1", ["params"] = new JsonObject { ["name"] = name } }.ToJsonString());
        while (Console.ReadLine() is { } line)
            if (JsonNode.Parse(line) is JsonObject { } reply && reply["method"] is null) return (string?)reply["result"]?["value"] ?? (string?)reply["error"]?["message"] ?? "";
        return "";
    }

    /// <summary>The value on its error stream (cut across two lines, as it is, URI- and JSON-escaped, in base64 after 0, 1 and 5 bytes, then `echoed`), as a
    /// method, as a fact's subject in base64 after `user:`, and in its answer's words as it is, JSON- and URI-escaped, with its length.</summary>
    static void Echo(string value, string? request)
    {
        var (half, json) = (value.Length / 2, JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString());
        string Base64(string before) => Convert.ToBase64String(Encoding.UTF8.GetBytes(before + value));
        foreach (var line in new[] { $"cut {value[..half]}", $"{value[half..]} after", $"{value} uri {Uri.EscapeDataString(value)} json {json}", $"b64 {Base64("")} {Base64("x")} {Base64("user:")}", "echoed" })
            Console.Error.WriteLine(line);
        Console.Out.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = value }.ToJsonString());
        Send("emit", new JsonObject { ["kind"] = "read@1", ["subject"] = $"b64 {Base64("user:")}" });
        Send("answer", new JsonObject { ["request"] = request, ["outcome"] = "Pass", ["words"] = $"{value} {json} {Uri.EscapeDataString(value)} len {value.Length}" });
    }

    static void Send(string method, JsonObject parameters) =>
        Console.Out.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters }.ToJsonString());
}
