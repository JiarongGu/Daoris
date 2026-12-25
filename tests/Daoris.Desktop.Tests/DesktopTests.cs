using System.Text.Json;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Views;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Desktop.Tests;

public sealed partial class DesktopTests : DesktopFixture
{
    [Fact]
    public async Task Shenora_replies_and_both_events_typecheck_against_the_generated_contract()
    {
        await Seed();
        var dispatcher = new MessageDispatcher();
        var events = new EventBus();
        var module = new ViewsModule(dispatcher, events);
        var ready = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var change = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var updates = events.Subscribe("VIEWS", "CHANGE", e =>
        {
            change.TrySetResult(Assert.IsType<JsonElement>(e.Payload));
            return Task.CompletedTask;
        });
        using var listener = events.Subscribe("VIEWS", "STATUS", e =>
        {
            if (e.Payload is JsonElement data && data.GetProperty("ready").GetBoolean()) ready.TrySetResult(data);
            return Task.CompletedTask;
        });
        using var ipc = new IpcHostBridge(new() { Dispatcher = dispatcher });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        var running = module.Feed.RunAsync(machine.Host(home), Daoris.Configuration.PressSeat.Desktop, stop.Token);
        try
        {
            await (await Task.WhenAny(ready.Task, running).WaitAsync(bound.Token));
            const string request = """{"module":"VIEWS","type":"OPEN","id":"first","payload":{"place":"session/7"}}""";
            var reply = await ipc.HandleIncomingAsync(request).WaitAsync(bound.Token);
            var data = JsonSerializer.Deserialize<JsonElement>(reply!).GetProperty("data");
            var run = data.GetProperty("snapshot").GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("kind").GetString() == "run");
            Assert.Equal("runtime", run.GetProperty("evidence").GetProperty("exit").GetProperty("cause").GetString());
            Assert.False(run.TryGetProperty("wait", out _));
            var status = await ready.Task.WaitAsync(bound.Token);
            var snapshot = data.Deserialize<OpenReply>(Messages.Json)!.Snapshot!;
            Assert.Equal(1, snapshot.Seq);
            module.Send(new(status.GetProperty("stream").GetInt64(), new(snapshot.Seq + 1, snapshot.Rows, ["old"])));
            var update = await change.Task.WaitAsync(bound.Token);
            const string expand = """{"module":"VIEWS","type":"CONTEXT","id":"second","payload":{"session":"7"}}""";
            var context = JsonSerializer.Deserialize<JsonElement>((await ipc.HandleIncomingAsync(expand).WaitAsync(bound.Token))!).GetProperty("data");
            Assert.False(context.TryGetProperty("refusal", out _));
            Assert.NotEmpty(context.GetProperty("waiting").EnumerateArray());
            const string send = """{"module":"VIEWS","type":"PRESS","id":"third","payload":{"row":"session/7","version":1,"verb":"send","payload":{"text":"more"},"operationId":"op"}}""";
            var press = JsonSerializer.Deserialize<JsonElement>((await ipc.HandleIncomingAsync(send).WaitAsync(bound.Token))!).GetProperty("data");
            Assert.Equal("views.stale", press.GetProperty("refusal").GetProperty("words").GetProperty("key").GetString());
            var file = Path.Combine(home.Folder, "wire.ts");
            await File.WriteAllTextAsync(file, $$"""
                import type { OpenReply, WindowStatus, WindowChange, ContextReply, PressReply } from '../../src/Daoris.Page/src/gen/views';
                const press: PressReply = {{press.GetRawText()}};
                const open: OpenReply = {{data.GetRawText()}};
                const status: WindowStatus = {{status.GetRawText()}};
                const change: WindowChange = {{update.GetRawText()}};
                const context: ContextReply = {{context.GetRawText()}};
                """, bound.Token);
            using var check = Start("node", Path.Combine(Root(), "src/Daoris.Page/node_modules/typescript/bin/tsc"),
                "--strict", "--noEmit", "--skipLibCheck", "--target", "es2022", file);
            await Passed(check);
        }
        finally { stop.Cancel(); await running.WaitAsync(TimeSpan.FromSeconds(5)); }
    }

    [Fact]
    public async Task A_busy_feed_holds_neither_the_thread_that_carries_messages_nor_their_order()
    {
        await Seed();
        var dispatcher = new MessageDispatcher();
        var events = new EventBus();
        var module = new ViewsModule(dispatcher, events);
        using var ipc = new IpcHostBridge(new() { Dispatcher = dispatcher });
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        // The feed publishes under the same gate as an open, so this stands in for reading a long conversation.
        using var listener = events.Subscribe("VIEWS", "STATUS", e =>
        {
            busy.TrySetResult();
            release.Wait(bound.Token);
            if (((JsonElement)e.Payload!).GetProperty("ready").GetBoolean()) ready.TrySetResult();
            return Task.CompletedTask;
        });
        Task<string?> Ask(string type, int id, object payload) => ipc.HandleIncomingAsync(JsonSerializer.Serialize(
            new { module = "VIEWS", type, id = id.ToString(System.Globalization.CultureInfo.InvariantCulture), payload }));
        // Every message of a window arrives on its one thread.
        Task<Task<string?>[]> Carry(params (string Type, object Payload)[] messages) => Task.Factory.StartNew(
            () => messages.Select((m, i) => Ask(m.Type, i, m.Payload)).ToArray(), TaskCreationOptions.LongRunning).WaitAsync(TimeSpan.FromSeconds(5), bound.Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        var running = Task.Run(() => module.Feed.RunAsync(machine.Host(home), Daoris.Configuration.PressSeat.Desktop, stop.Token));
        try
        {
            await busy.Task.WaitAsync(bound.Token);
            var waiting = await Carry(("OPEN", new { place = "home" }), ("PRESS", new { row = "home", version = 0, verb = "select", operationId = "one" }));
            Assert.All(waiting, reply => Assert.False(reply.IsCompleted));
            release.Set();
            await Task.WhenAll(waiting).WaitAsync(bound.Token);
            await ready.Task.WaitAsync(bound.Token);
            var visits = Enumerable.Range(0, 20).Select(i => ("OPEN", (object)new { place = i % 2 == 0 ? "home" : "session/7" })).ToArray();
            var replies = await Task.WhenAll(await Carry(visits)).WaitAsync(bound.Token);
            var steps = replies.Select(reply => JsonSerializer.Deserialize<JsonElement>(reply!).GetProperty("data").GetProperty("snapshot").GetProperty("seq").GetInt64());
            Assert.Equal(Enumerable.Range(1, visits.Length).Select(n => (long)n), steps);
        }
        finally { release.Set(); stop.Cancel(); await running.WaitAsync(TimeSpan.FromSeconds(5)); }
    }
}

public sealed class DialogTests
{
    [Theory]
    [InlineData("en", "earlier build.*Keep.*new.*DAORIS_HOME")]
    [InlineData("zh-Hans", "较早版本.*保留.*新.*DAORIS_HOME")]
    public void An_earlier_home_explains_how_to_keep_the_original_in_the_native_dialog(string language, string words)
    {
        System.Globalization.CultureInfo.CurrentUICulture = new(language);
        Assert.Matches(words, ViewsModule.Describe(new EarlierBuildException()));
    }

    [Theory]
    [InlineData("en", "Open Daoris again")]
    [InlineData("zh-Hans", "重新打开就能继续")]
    public void A_window_that_could_not_be_brought_back_says_why_it_is_gone(string language, string words)
    {
        System.Globalization.CultureInfo.CurrentUICulture = new(language);
        Assert.Contains(words, ViewsModule.Describe(new Host.WindowLostException()));
    }

    [Theory]
    [InlineData("en", "Daoris\\.Work\\.dll.*whole archive")]
    [InlineData("zh-Hans", "Daoris\\.Work\\.dll.*完整")]
    public void A_program_file_that_did_not_come_along_is_named_with_what_to_do(string language, string words)
    {
        System.Globalization.CultureInfo.CurrentUICulture = new(language);
        var absent = new FileNotFoundException("Could not load file or assembly.", "Daoris.Work, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");
        Assert.Matches(words, ViewsModule.Describe(new TypeInitializationException("Daoris.Host.Wiring", absent)));
        // A file of the person's own is no part of the program.
        Assert.Equal("gone", ViewsModule.Describe(new FileNotFoundException("gone", "D:/notes.md")));
    }

    [Fact]
    public void The_native_dialog_reports_the_same_restart_and_cause_as_the_page()
    {
        var loss = new RuntimeService.RestartRequired("7", new IOException("record lost"));
        Assert.Equal(WindowFeed.Describe(loss), ViewsModule.Describe(loss));
    }
}
