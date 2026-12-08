using System.IO.Pipelines;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Kernel.Tests;

// The line peer over an in-memory pipe pair: the test is the other side, and the process's end is a task it completes.
public class JsonLinesPeerTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    sealed class Wire
    {
        public readonly Pipe In = new(), Out = new();   // In: the other side writes, the peer reads; Out: the peer writes, the other side reads
        public readonly TaskCompletionSource<int> Exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly List<string> Heard = [], Logged = [];
        public readonly CancellationToken Token = new CancellationTokenSource(Guard).Token;
        public readonly JsonLinesPeer Peer;
        readonly IAsyncEnumerator<string> sent;

        public Wire(Action<string>? incoming = null, int maxLine = int.MaxValue)
        {
            Peer = new JsonLinesPeer(new DuplexPipe(In.Reader, Out.Writer), Exit.Task, (method, _) => { lock (Heard) Heard.Add(method); incoming?.Invoke(method); },
                words => { lock (Logged) Logged.Add(words); }, maxLine);
            sent = new LineReader(Out.Reader).Lines(Token).GetAsyncEnumerator(Token);
        }

        public async Task<List<JsonObject>> Sent(int count)
        {
            var all = new List<JsonObject>();
            while (all.Count < count && await sent.MoveNextAsync()) all.Add(JsonLinesPeer.Parse(sent.Current)!);
            return all;
        }
    }

    [Fact]
    public async Task A_request_is_answered_by_the_reply_bearing_its_id_and_an_error_reply_throws_its_words_and_code()
    {
        var w = new Wire();
        var first = w.Peer.RequestAsync("first", new JsonObject { ["n"] = 1 }, w.Token);
        var second = w.Peer.RequestAsync("second", new JsonObject(), w.Token);
        var sent = await w.Sent(2);
        Assert.Equal(["first", "second"], sent.Select(m => JsonLinesPeer.Text(m["method"])));
        Assert.All(sent, m => Assert.Equal("2.0", JsonLinesPeer.Text(m["jsonrpc"])));
        w.In.Writer.WriteLine(new JsonObject { ["id"] = sent[1]["id"]!.DeepClone(), ["result"] = "two" }.ToJsonString());
        w.In.Writer.WriteLine(new JsonObject { ["id"] = sent[0]["id"]!.DeepClone(), ["error"] = new JsonObject { ["code"] = -32000, ["message"] = "refused" } }.ToJsonString());
        Assert.Equal("two", JsonLinesPeer.Text(await second.WaitAsync(Guard)));
        var error = await Assert.ThrowsAsync<PeerError>(() => first.WaitAsync(Guard));
        Assert.Equal(("refused", -32000L, false), (error.Message, error.Code, error.FromExit));
    }

    [Fact]
    public async Task What_the_other_side_sends_with_a_method_reaches_incoming_in_order_and_one_that_cannot_be_acted_on_is_logged_and_passed_over()
    {
        var w = new Wire(incoming: method => { if (method == "bad") throw new InvalidOperationException("no"); });
        foreach (var line in new[] { """{"method":"one"}""", "not json", """{"method":"bad"}""", """{"method":"two","params":{}}""" }) w.In.Writer.WriteLine(line);
        w.In.Writer.Complete();
        w.Exit.SetResult(0);
        Assert.Equal(0, await w.Peer.Ended.WaitAsync(Guard));
        Assert.Equal(["one", "bad", "two"], w.Heard);
        Assert.Contains("InvalidOperationException", Assert.Single(w.Logged));
    }

    [Fact]
    public async Task When_the_output_ends_every_owed_reply_fails_as_the_exit_naming_its_code_and_a_later_request_fails_at_once()
    {
        var w = new Wire();
        var owed = w.Peer.RequestAsync("owed", new JsonObject(), w.Token);
        w.In.Writer.Complete();
        w.Exit.SetResult(3);
        var error = await Assert.ThrowsAsync<PeerError>(() => owed.WaitAsync(Guard));
        Assert.True(error.FromExit);
        Assert.Contains("3", error.Message);
        await w.Peer.Ended.WaitAsync(Guard);
        Assert.True((await Assert.ThrowsAsync<PeerError>(() => w.Peer.RequestAsync("later", new JsonObject(), w.Token))).FromExit);
    }

    [Fact]
    public async Task A_line_past_the_bound_faults_the_end_and_fails_every_owed_reply()
    {
        var w = new Wire(maxLine: 10);
        var owed = w.Peer.RequestAsync("owed", new JsonObject(), w.Token);
        w.In.Writer.WriteLine(new string('x', 50));
        await Assert.ThrowsAsync<InvalidDataException>(() => w.Peer.Ended.WaitAsync(Guard));
        Assert.True((await Assert.ThrowsAsync<PeerError>(() => owed.WaitAsync(Guard))).FromExit);
    }

    [Fact]
    public void A_send_once_the_other_side_no_longer_reads_throws_an_IOException()
    {
        var w = new Wire();
        w.Out.Reader.Complete();
        Assert.Throws<IOException>(() => w.Peer.Send(new JsonObject { ["method"] = "unread" }));
    }
}
