using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Daoris.Driver.Tests;

public sealed class McpClientTests : IDisposable
{
    readonly CancellationToken ct = Patience.Token;
    readonly Pipe asked = new(), answered = new();
    readonly StreamReader hears;
    readonly McpClient connection;

    public McpClientTests()
    {
        hears = new(asked.Reader.AsStream());
        connection = new(asked.Writer.AsStream(), answered.Reader.AsStream(), "guest", "1") { Folder = "D:/我的 旅行" };
    }

    public void Dispose() => hears.Dispose();

    async Task<JsonElement> Hears(string method)
    {
        var line = JsonElement.Parse(await hears.ReadLineAsync(ct) ?? throw new IOException("closed"));
        Assert.Equal(method, line.GetProperty("method").GetString());
        return line;
    }

    async Task Says(string line) => await answered.Writer.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct);
    Task Answers(JsonElement to, string result) => Says($$"""{"jsonrpc":"2.0","id":{{to.GetProperty("id")}},"result":{{result}}}""");
    Task Declines(JsonElement to, int code, string why) => Says($$$"""{"jsonrpc":"2.0","id":{{{to.GetProperty("id")}}},"error":{"code":{{{code}}},"message":"{{{why}}}"}}""");

    async Task<McpClient> Open(string tools = """{"tools":[{"name":"find"}]}""")
    {
        var opening = connection.OpenAsync(ct);
        await Answers(await Hears("initialize"), "{}");
        await Hears("notifications/initialized");
        await Answers(await Hears("tools/list"), tools);
        await opening;
        return connection;
    }

    static readonly JsonElement Pear = JsonElement.Parse("""{"fruit":"梨"}""");

    [Fact]
    public async Task Its_tools_are_read_over_every_page_and_past_what_the_program_logs()
    {
        var opening = connection.OpenAsync(ct);
        await Says("listening");
        await Answers(await Hears("initialize"), "{}");
        await Hears("notifications/initialized");
        await Answers(await Hears("tools/list"), """{"tools":[{"name":"find","title":"Find","description":"Finds","inputSchema":{"type":"object","x":1}}],"nextCursor":"2"}""");
        var second = await Hears("tools/list");
        Assert.Equal("2", second.GetProperty("params").GetProperty("cursor").GetString());
        await Answers(second, """{"tools":[{"name":"erase","annotations":{"title":"Erase","destructiveHint":true}}]}""");
        await opening;
        var tools = connection.Tools;
        Assert.Equal([("find", "Find", "Finds", """{"type":"object","x":1}""", false), ("erase", "Erase", "", """{"type":"object"}""", true)],
            tools.Select(t => (t.Name, t.Title!, t.Description, t.Input.GetRawText(), t.Destructive)));
    }

    [Fact]
    public async Task A_program_that_offers_no_tools_is_open_and_one_that_declines_the_greeting_is_not()
    {
        var opening = connection.OpenAsync(ct);
        await Answers(await Hears("initialize"), "{}");
        await Hears("notifications/initialized");
        await Declines(await Hears("tools/list"), -32601, "no such method");
        await opening;
        Assert.Empty(connection.Tools);

        using var other = new McpClientTests();
        var refused = other.connection.OpenAsync(ct);
        await other.Declines(await other.Hears("initialize"), -32000, "sign in first");
        Assert.Equal("sign in first", (await Assert.ThrowsAnyAsync<Exception>(() => refused)).Message);
    }

    [Fact]
    public async Task Calls_made_together_each_get_their_own_answer_in_any_order()
    {
        var open = await Open();
        var calls = Enumerable.Range(0, 20).Select(n => open.CallAsync($"t{n}", Pear, ct)).ToList();
        var lines = new List<JsonElement>();
        foreach (var _ in calls) lines.Add(await Hears("tools/call"));
        Assert.All(lines, line => Assert.Equal("梨", line.GetProperty("params").GetProperty("arguments").GetProperty("fruit").GetString()));
        lines.Reverse();
        foreach (var line in lines)
            await Answers(line, $$"""{"content":[{"type":"text","text":"{{line.GetProperty("params").GetProperty("name").GetString()}}"}]}""");
        Assert.Equal(calls.Select((_, n) => $"t{n}"), (await Task.WhenAll(calls)).Select(r => r.Text));
    }

    [Fact]
    public async Task What_a_tool_returns_becomes_words_and_files_and_its_refusal_a_failure()
    {
        var open = await Open();
        async Task<McpResult> Call(string result)
        {
            var call = open.CallAsync("find", Pear, ct);
            await Answers(await Hears("tools/call"), result);
            return await call;
        }
        var drawn = await Call("""
            {"content":[{"type":"text","text":"drawn"},{"type":"image","mimeType":"image/jpeg","data":"cGl4ZWxz"},{"type":"resource","resource":{"text":"noted"}},{"type":"resource_link","name":"map","uri":"file:///map"}]}
            """.Trim());
        Assert.Equal(("drawn\nnoted\nmap file:///map", false), (drawn.Text, drawn.Failed));
        var file = Assert.Single(drawn.Files);
        Assert.Equal(("image/jpeg", "pixels"), (file.Type, Encoding.UTF8.GetString(file.Content)));
        Assert.Equal("""{"n":1}""", (await Call("""{"structuredContent":{"n":1}}""")).Text);
        Assert.True((await Call("""{"content":[{"type":"text","text":"no pear"}],"isError":true}""")).Failed);

        var declined = open.CallAsync("find", Pear, ct);
        await Declines(await Hears("tools/call"), -32602, "no such tool");
        Assert.Equal(("no such tool", true), await declined is var result ? (result.Text, result.Failed) : default);
    }

    [Fact]
    public async Task A_call_given_up_is_told_to_the_program_which_goes_on_with_the_others()
    {
        var open = await Open();
        using var gone = new CancellationTokenSource();
        var left = open.CallAsync("slow", Pear, gone.Token);
        var line = await Hears("tools/call");
        gone.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left);
        Assert.Equal(line.GetProperty("id").GetInt64(), (await Hears("notifications/cancelled")).GetProperty("params").GetProperty("requestId").GetInt64());
        await Answers(line, "{}");   // too late for anyone
        var next = open.CallAsync("find", Pear, ct);
        await Answers(await Hears("tools/call"), """{"content":[{"type":"text","text":"here"}]}""");
        Assert.Equal("here", (await next).Text);
    }

    [Fact]
    public async Task A_program_that_stops_while_its_input_is_full_releases_the_writer()
    {
        var full = new Pipe(new PipeOptions(pauseWriterThreshold: 1, resumeWriterThreshold: 1));
        await using var client = new McpClient(full.Writer.AsStream(), answered.Reader.AsStream(), "guest", "1");
        var opening = client.OpenAsync(ct);
        var greeting = await full.Reader.ReadAsync(ct);
        try
        {
            await answered.Writer.CompleteAsync();
            await Assert.ThrowsAsync<IOException>(() => opening.WaitAsync(ct));
        }
        finally
        {
            full.Reader.AdvanceTo(greeting.Buffer.End);
            await full.Reader.CompleteAsync();
        }
    }

    [Fact]
    public async Task A_program_that_stops_ends_the_calls_it_had_and_every_later_one()
    {
        var open = await Open();
        var had = open.CallAsync("find", Pear, ct);
        await Hears("tools/call");
        await answered.Writer.CompleteAsync();
        Assert.Equal("It closed its output.", (await Assert.ThrowsAsync<IOException>(() => had)).Message);
        await Assert.ThrowsAsync<IOException>(() => open.CallAsync("find", Pear, ct));
    }

    [Fact]
    public async Task It_may_ask_which_folder_it_works_in_and_is_told_what_is_not_offered()
    {
        await Open();
        async Task<JsonElement> Reply(string method)
        {
            await Says($$"""{"jsonrpc":"2.0","id":"a","method":"{{method}}"}""");
            var reply = JsonElement.Parse((await hears.ReadLineAsync(ct))!);
            Assert.Equal("a", reply.GetProperty("id").GetString());
            return reply;
        }
        var root = Assert.Single((await Reply("roots/list")).GetProperty("result").GetProperty("roots").EnumerateArray());
        Assert.Equal(("file:///D:/%E6%88%91%E7%9A%84%20%E6%97%85%E8%A1%8C", "我的 旅行"), (root.GetProperty("uri").GetString(), root.GetProperty("name").GetString()));
        Assert.Equal(-32601, (await Reply("sampling/createMessage")).GetProperty("error").GetProperty("code").GetInt32());
    }
}
