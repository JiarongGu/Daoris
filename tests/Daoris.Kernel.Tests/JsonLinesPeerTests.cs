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
        public readonly Pipe In = new(), Out;   // In: the other side writes, the peer reads; Out: the peer writes, the other side reads
        public readonly TaskCompletionSource<int> Exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly FakeClock Clock = new();
        public readonly List<string> Heard = [], Logged = [];
        public readonly CancellationToken Token = new CancellationTokenSource(Guard).Token;
        public readonly JsonLinesPeer Peer;
        readonly IAsyncEnumerator<string> sent;

        public Wire(Action<string>? incoming = null, int maxLine = int.MaxValue, PipeOptions? output = null)
        {
            Out = new Pipe(output ?? PipeOptions.Default);
            Peer = new JsonLinesPeer(new LineReader(In.Reader, maxLine), Out.Writer, Exit.Task, Clock, (method, _) => { lock (Heard) Heard.Add(method); incoming?.Invoke(method); },
                words => { lock (Logged) Logged.Add(words); });
            sent = new LineReader(Out.Reader).GetAsyncEnumerator(Token);
        }

        public Task Say(string line) => In.Writer.WriteLineAsync(line, Token);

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
        await w.Say(new JsonObject { ["id"] = sent[1]["id"]!.DeepClone(), ["result"] = "two" }.ToJsonString());
        await w.Say(new JsonObject { ["id"] = sent[0]["id"]!.DeepClone(), ["error"] = new JsonObject { ["code"] = -32000, ["message"] = "refused" } }.ToJsonString());
        Assert.Equal("two", JsonLinesPeer.Text(await second.WaitAsync(Guard)));
        var error = await Assert.ThrowsAsync<PeerError>(() => first.WaitAsync(Guard));
        Assert.Equal(("refused", -32000L, false), (error.Message, error.Code, error.FromExit));
    }

    [Fact]
    public async Task What_the_other_side_sends_with_a_method_reaches_incoming_in_order_and_one_that_cannot_be_acted_on_is_logged_and_passed_over()
    {
        var w = new Wire(incoming: method => { if (method == "bad") throw new InvalidOperationException("no"); });
        foreach (var line in new[] { """{"method":"one"}""", "not json", """{"method":"bad"}""", """{"method":"two","params":{}}""" }) await w.Say(line);
        w.In.Writer.Complete();
        w.Exit.SetResult(0);
        Assert.Equal(0, await w.Peer.Ended.WaitAsync(Guard));
        Assert.Equal(["one", "bad", "two"], w.Heard);
        Assert.Contains("InvalidOperationException", Assert.Single(w.Logged));
    }

    [Fact]
    public async Task Once_the_output_ends_and_the_program_then_exits_every_owed_reply_fails_naming_its_exit_code_and_a_later_request_fails_at_once()
    {
        var w = new Wire();
        var owed = w.Peer.RequestAsync("owed", new JsonObject(), w.Token);
        w.In.Writer.Complete();   // the real order: a program's output ends as it exits, a moment before its exit is known
        await w.Clock.UntilWaiting(w.Clock.Now + JsonLinesPeer.ExitGrace, w.Token);
        w.Exit.SetResult(3);
        var error = await Assert.ThrowsAsync<PeerError>(() => owed.WaitAsync(Guard));
        Assert.True(error.FromExit);
        Assert.Contains("3", error.Message);
        await w.Peer.Ended.WaitAsync(Guard);
        Assert.True((await Assert.ThrowsAsync<PeerError>(() => w.Peer.RequestAsync("later", new JsonObject(), w.Token))).FromExit);
    }

    [Fact]
    public async Task A_program_that_closes_its_output_and_runs_on_fails_every_owed_reply_once_its_exit_is_past_due_and_a_later_request_at_once()
    {
        var w = new Wire();
        var owed = w.Peer.RequestAsync("owed", new JsonObject(), w.Token);
        w.In.Writer.Complete();   // and it never exits
        var due = w.Clock.Now + JsonLinesPeer.ExitGrace;
        await w.Clock.UntilWaiting(due, w.Token);
        Assert.False(owed.IsCompleted);   // its exit may yet come
        w.Clock.Now = due;
        Assert.True((await Assert.ThrowsAsync<PeerError>(() => owed.WaitAsync(Guard))).FromExit);
        Assert.True((await Assert.ThrowsAsync<PeerError>(() => w.Peer.RequestAsync("later", new JsonObject(), w.Token).WaitAsync(Guard))).FromExit);
        Assert.False(w.Peer.Ended.IsCompleted);   // its end is the exit's
    }

    [Fact]
    public async Task A_line_past_the_bound_faults_the_end_and_fails_every_owed_reply()
    {
        var w = new Wire(maxLine: 10);
        var owed = w.Peer.RequestAsync("owed", new JsonObject(), w.Token);
        await w.Say(new string('x', 50));
        await Assert.ThrowsAsync<InvalidDataException>(() => w.Peer.Ended.WaitAsync(Guard));
        Assert.True((await Assert.ThrowsAsync<PeerError>(() => owed.WaitAsync(Guard))).FromExit);
    }

    [Fact]
    public async Task A_send_once_the_other_side_no_longer_reads_throws_an_IOException()
    {
        var w = new Wire();
        w.Out.Reader.Complete();
        await Assert.ThrowsAsync<IOException>(() => w.Peer.SendAsync(new JsonObject { ["method"] = "unread" }, w.Token));
    }

    // The other side stops reading and its pipe fills: the writes wait without holding a thread, in order, and a caller's cancellation ends its own wait.
    [Fact]
    public async Task Writes_to_a_side_that_stopped_reading_wait_without_a_thread_and_a_request_ends_at_its_cancellation()
    {
        var w = new Wire(output: new PipeOptions(pauseWriterThreshold: 64, resumeWriterThreshold: 32));
        using var cancel = new CancellationTokenSource();
        var first = w.Peer.RequestAsync("first", new JsonObject { ["fill"] = new string('x', 256) }, cancel.Token);
        var second = w.Peer.SendAsync(new JsonObject { ["method"] = "second" }, cancel.Token);
        Assert.False(first.IsCompleted || second.IsCompleted);   // both calls came back to this thread, their writes pending
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(Guard));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second.WaitAsync(Guard));
        var sent = await w.Sent(1);   // the other side reads again: the first write, begun, still goes out whole
        Assert.Equal("first", JsonLinesPeer.Text(sent[0]["method"]));
    }
}
