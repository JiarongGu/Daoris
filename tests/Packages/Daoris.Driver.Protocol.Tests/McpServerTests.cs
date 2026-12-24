using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Daoris.Driver.Tests;

public sealed class McpServerTests
{
    readonly CancellationToken ct = Patience.Token;
    readonly Pipe asked = new(), answered = new();
    static readonly JsonElement Any = JsonElement.Parse("""{"type":"object"}""");
    static readonly McpServer Garden = new("garden", "2", [new("water", "Waters a bed", Any) { Title = "Water" }, new("wait", "Waits for rain", Any) { Destructive = true }]);

    Task Serve(Func<string, JsonElement, CancellationToken, Task<McpResult>> call) => Garden.ServeAsync(answered.Writer.AsStream(), asked.Reader.AsStream(), call, ct);
    async Task Says(string line) => await asked.Writer.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct);

    [Fact]
    public void An_embedded_host_brings_nothing_else_of_Daoris() =>
        Assert.DoesNotContain(typeof(McpServer).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Daoris.", StringComparison.Ordinal));

    [Fact]
    public async Task A_client_sees_the_tools_and_reads_words_files_and_failures()
    {
        var serving = Serve((tool, given, _) => given.Said("bed") switch
        {
            "north" => Task.FromResult(new McpResult($"{tool} north") { Files = [new("image/png", "leaf"u8.ToArray()), new("application/pdf", "plan"u8.ToArray())] }),
            _ => throw new ArgumentException("Which bed?"),
        });
        var client = new McpClient(asked.Writer.AsStream(), answered.Reader.AsStream(), "guest", "1");
        await client.OpenAsync(ct);
        Assert.Equal([("water", "Water", false), ("wait", null, true)], client.Tools.Select(t => (t.Name, t.Title, t.Destructive)));

        var watered = await client.CallAsync("water", JsonElement.Parse("""{"bed":"north"}"""), ct);
        Assert.Equal(("water north", false), (watered.Text, watered.Failed));
        Assert.Equal([("image/png", "leaf"), ("application/pdf", "plan")], watered.Files.Select(f => (f.Type!, Encoding.UTF8.GetString(f.Content))));
        Assert.Equal(new McpResult("Which bed?", true).ToString(), (await client.CallAsync("water", Any, ct)).ToString());
        Assert.Equal((true, "There is no tool dig."), await client.CallAsync("dig", Any, ct) is var none ? (none.Failed, none.Text) : default);
        await asked.Writer.CompleteAsync();
        await serving;
    }

    /// <summary>A client that is told a version it does not know leaves, so an older one is answered in its own.</summary>
    [Fact]
    public async Task A_client_is_greeted_in_its_own_version_and_may_send_several_messages_in_one_line()
    {
        var serving = Serve((_, _, _) => throw new InvalidOperationException());
        using var hears = new StreamReader(answered.Reader.AsStream());
        foreach (var (wanted, given) in new[] { ("2025-06-18", "2025-06-18"), ("2024-11-05", "2024-11-05"), ("2099-01-01", Mcp.Version) })
        {
            await Says($$$"""{"jsonrpc":"2.0","id":"a","method":"initialize","params":{"protocolVersion":"{{{wanted}}}"}}""");
            Assert.Equal(given, JsonElement.Parse((await hears.ReadLineAsync(ct))!).GetProperty("result").GetProperty("protocolVersion").GetString());
        }
        await Says("""[{"jsonrpc":"2.0","method":"notifications/initialized"},{"jsonrpc":"2.0","id":1,"method":"ping"},{"jsonrpc":"2.0","id":2,"method":"prompts/list"}]""");
        Assert.Equal("""{"jsonrpc":"2.0","id":1,"result":{}}""", await hears.ReadLineAsync(ct));
        Assert.Equal(JsonRpc.UnknownMethod, JsonElement.Parse((await hears.ReadLineAsync(ct))!).GetProperty("error").GetProperty("code").GetInt32());
        await asked.Writer.CompleteAsync();
        await serving;
    }

    [Fact]
    public async Task A_call_given_up_is_cancelled_alone_and_the_end_of_the_client_cancels_the_rest()
    {
        var (begun, ended) = (Marks(), Marks());
        static Dictionary<string, TaskCompletionSource> Marks() => new() { ["one"] = new(), ["two"] = new() };
        var serving = Serve(async (_, given, stop) =>
        {
            var name = given.Name("name");
            begun[name].SetResult();
            try { await Task.Delay(Timeout.Infinite, stop); }
            finally { ended[name].SetResult(); }
            return new("never");
        });
        var client = new McpClient(asked.Writer.AsStream(), answered.Reader.AsStream(), "guest", "1");
        await client.OpenAsync(ct);
        using var gone = new CancellationTokenSource();
        var one = client.CallAsync("wait", JsonElement.Parse("""{"name":"one"}"""), gone.Token);
        var two = client.CallAsync("wait", JsonElement.Parse("""{"name":"two"}"""), ct);
        await Task.WhenAll(begun.Values.Select(b => b.Task)).WaitAsync(ct);
        gone.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => one);
        await ended["one"].Task.WaitAsync(ct);
        Assert.True((await client.CallAsync("dig", Any, ct)).Failed);   // The talk goes on.
        Assert.False(ended["two"].Task.IsCompleted);
        await asked.Writer.CompleteAsync();
        await serving;
        await ended["two"].Task.WaitAsync(ct);
        await answered.Writer.CompleteAsync();
        await Assert.ThrowsAsync<IOException>(() => two);
    }
}
