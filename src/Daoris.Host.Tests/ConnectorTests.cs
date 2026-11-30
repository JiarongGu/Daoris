using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The builder's connector: an MCP server on stdio with two tools, reaching the host by a door of its own that is never the owner's.</summary>
[Trait("Category", "Process")]
public class ConnectorTests
{
    /// <summary>`daoris-host connect` over the home: each request is a line in; the answers are read until the input ends it.</summary>
    static async Task<List<JsonObject>> ConnectAsync(Home home, params object[] requests)
    {
        var info = new ProcessStartInfo(Home.Exe) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "connect", home.Folder, "line-1" }) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            foreach (var request in requests) await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
            process.StandardInput.Close();
            var answers = new List<JsonObject>();
            while (await process.StandardOutput.ReadLineAsync(stop.Token) is { } line) answers.Add(JsonNode.Parse(line)!.AsObject());
            await process.WaitForExitAsync(stop.Token);
            return answers;
        }
        finally { if (!process.HasExited) process.Kill(true); }
    }

    static object Call(int id, string tool, object arguments) => new { jsonrpc = "2.0", id, method = "tools/call", @params = new { name = tool, arguments } };

    [Fact]
    public async Task The_connector_offers_exactly_ask_and_say_and_refuses_any_other_tool()
    {
        using var home = new Home();
        await home.ServeAsync();

        var answers = await ConnectAsync(home,
            new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2024-11-05" } },
            new { jsonrpc = "2.0", method = "notifications/initialized" },
            new { jsonrpc = "2.0", id = 2, method = "tools/list" },
            Call(3, "close", new { quest = "q" }),
            Call(4, "approve", new { }),
            Call(5, "land", new { }));

        Assert.Equal("daoris", answers[0]["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal(["ask", "say"], answers[1]["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).Order());
        Assert.All(answers.Skip(2), a => Assert.Equal(-32602, a["error"]!["code"]!.GetValue<int>()));
        Assert.Equal(5, answers.Count);   // the notification was not answered
    }

    [Fact]
    public async Task A_call_reaches_the_host_for_its_line_and_is_refused_for_a_line_it_does_not_hold()
    {
        using var home = new Home();
        await home.ServeAsync();

        var answers = await ConnectAsync(home, Call(1, "ask", new { role = "reviewer", words = "is it sound?" }), Call(2, "say", new { words = "stuck" }), Call(3, "ask", new { role = "" }));

        Assert.All(answers.Take(2), a => Assert.True(a["result"]!["isError"]!.GetValue<bool>()));
        Assert.Contains("no line line-1", answers[0]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("no line line-1", answers[1]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.True(answers[2]["result"]!["isError"]!.GetValue<bool>());   // a call without its words never reaches the host
    }

    [Theory]
    [InlineData("answer", new[] { "n-1", "yes", "go on" })]
    [InlineData("policy", new[] { "propose", "unclassed:machine:none" })]
    [InlineData("policy", new[] { "accept", "p-1", "digest" })]
    [InlineData("stop", new[] { "line-1", "no" })]
    [InlineData("hand-over", new[] { "line-1", "codex-acp" })]
    [InlineData("ask", new[] { "r", "a quest" })]
    public async Task An_answer_a_policy_or_any_owners_press_sent_through_the_agents_door_is_refused_as_not_the_owners(string verb, string[] args)
    {
        using var home = new Home();
        await home.ServeAsync();
        await using var client = new NamedPipeClientStream(".", home.Lock()["pipe"]!.GetValue<string>() + "-agents", PipeDirection.InOut, PipeOptions.Asynchronous);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await client.ConnectAsync(stop.Token);
        await client.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { verb, args }) + "\n"), stop.Token);
        await client.FlushAsync(stop.Token);

        var answer = JsonNode.Parse((await new StreamReader(client, Encoding.UTF8).ReadLineAsync(stop.Token))!)!.AsObject();

        Assert.False(answer["ok"]!.GetValue<bool>());
        Assert.Contains("not the owner's", answer["text"]!.GetValue<string>());
        Assert.False(File.Exists(Path.Combine(home.Folder, "work", "risk.json")));   // no policy changed
    }
}
