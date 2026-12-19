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
            module.Send(new(status.GetProperty("stream").GetInt64(), new(snapshot.Seq + 1, snapshot.Rows, [new("old", 3)])));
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
}

public sealed class DialogTests
{
    [Theory]
    [InlineData("en", "earlier build.*must purge")]
    [InlineData("zh-Hans", "较早版本.*必须清空")]
    public void An_earlier_home_explains_the_required_purge_in_the_native_dialog(string language, string words)
    {
        System.Globalization.CultureInfo.CurrentUICulture = new(language);
        Assert.Matches(words, ViewsModule.Describe(new EarlierBuildException()));
    }

    [Fact]
    public void The_native_dialog_reports_the_same_restart_and_cause_as_the_page()
    {
        var loss = new RuntimeService.RestartRequired("7", new IOException("record lost"));
        Assert.Equal(WindowFeed.Describe(loss), ViewsModule.Describe(loss));
    }
}
