using System.Text;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Plugins.Tests;

public sealed class ToolTests : IAsyncLifetime
{
    const string Tool = "plugin.orchard.pick";
    const string Manifest = """
        {"plugins":{"orchard":{"command":["picker","two words"],"tools":{
            "pick":{"description":"Pick fruit","input":{"properties":{"fruit":{"type":"string"}},"required":["fruit"]}}},
            "rules":{"act.own.write@1":false}}}}
        """;
    readonly Scripted driver = new(Rig.Provider);
    readonly CancellationToken until = Patience.Token;
    Rig rig = null!;
    Task running = null!;

    public async Task InitializeAsync()
    {
        rig = await Rig.Open(Rig.Machine(), drivers: driver);
        rig.Files.CreateFolder(FilePath.Parse("/work"));
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), Encoding.UTF8.GetBytes(Manifest));
        var settings = """
            {"version":1,"repositoryFolder":"/work",
             "roles":{"reader":{"doors":{"plugin.orchard.pick":false}},"guest":{"doors":{"plugin.orchard.pick":"ask"}}}}
            """;
        var saved = await rig.Window.CallAsync(new(ConfigurationService.Write, "settings")
        {
            Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = settings,
            Attrs = Attrs.None.With("scope", "repositories/garden"),
        }, cancel: until);
        Assert.True(saved.Reply?.Message.Kind == ConfigurationService.Written, saved.Reply?.Message.Text);
        running = (await PluginService.OpenAsync(rig.Plugins, FakeClock.Lease, rig.Clock, until)).RunAsync();
    }

    public async Task DisposeAsync()
    {
        await rig.Plugins.DisposeAsync();
        if (running is not null) await running.WaitAsync(until);
        await rig.DisposeAsync();
    }

    async Task<string> StartTool(string role = "writer")
    {
        driver.Tools = [(Tool, new { fruit = "苹果" })];
        var start = rig.Starting("pick", role: role);
        var answer = await rig.Window.CallAsync(start with { Attrs = start.Attrs.With("repository", "garden") }, cancel: until);
        return Assert.IsType<Value.Text>(answer.Reply!.Message.Attrs["session"]).V;
    }

    async Task<Handle> Agent(string role, string repo = "garden")
    {
        var prepared = await rig.Window.CallAsync(new(ConfigurationService.Prepare, role)
        {
            Request = true, Deadline = rig.Clock.Now + FakeClock.Lease,
            Attrs = Attrs.None.With("session", role).With("attempt", 1).With("role", role).With("repository", repo),
        }, cancel: until);
        return rig.Attach(Given.FromBody(prepared.Reply!.Message.Body).Consumer!.Value);
    }

    Message Call(string session, string body = """{"fruit":"apple"}""") => new(Act(Tool), session)
    {
        Request = true, Key = "pick/" + session, Deadline = rig.Clock.Now + FakeClock.Lease,
        Attrs = Attrs.None.With("repository", "garden").With("role", "writer"), Body = body,
    };

    [Fact]
    public async Task Driver_and_program_share_the_schema_and_a_person_can_hold_the_call_before_admission()
    {
        var input = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("picker", async (io, ct) =>
        {
            var frame = JsonElement.Parse(await new StreamReader(io.Input).ReadToEndAsync(ct));
            input.SetResult(frame);
            if (io.Arguments.Single() != "two words" || io.WorkingFolder.Text != "/work") return 1;
            var request = frame.GetProperty("request");
            await io.Output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new { request, result = "picked" }), ct);
            return 0;
        });
        var id = await StartTool("guest");
        var ask = await rig.Asked();
        Assert.Equal(Act(Tool), WindowCard.Read(ask.Message.Message).Kind);
        var door = Assert.Single(driver.Starts).Doors[Tool];
        Assert.Equal("Pick fruit", door.Description);
        Assert.Throws<JsonException>(() => door.ReadInput(JsonElement.Parse("{}")));
        Assert.False(input.Task.IsCompleted);
        await rig.Answer(ask, "once");
        var frame = await input.Task.WaitAsync(until);
        Assert.Equal("苹果", frame.GetProperty("arguments").GetProperty("fruit").GetString());
        Assert.Equal("pick", frame.GetProperty("tool").GetString());
        await rig.Until(Rig.Became(id, SessionState.Done));
        var log = rig.Record();
        var call = Assert.Single(log, m => m.Message.Kind == Act(Tool));
        Assert.Equal(call.Message.Key, frame.GetProperty("key").GetString());
        var demand = Assert.Single(log, m => m.Message.Kind == AdmissionService.Ask &&
            m.Message.Attrs["kind"] == Value.Of(Demand.ProgramKind));
        Assert.Equal(id, demand.Message.Subject);
        Assert.Equal(Value.Of("garden"), demand.Message.Attrs["repository"]);
        Assert.True(call.Seq < demand.Seq && demand.Seq < log.First(m => m.Message.Kind == HalProtocol.Start).Seq);
        Assert.Contains(log, m => m.Message.Kind == ActOutcome && SessionFact.Read(m.Message) is
            SessionFact.ActEnded { End: ActEnd.Done, Result.Text: "picked" });
        Assert.Equal(0, rig.Processes.Alive);
    }

    [Fact]
    public async Task Neither_a_forged_place_nor_invalid_arguments_nor_a_denied_role_can_launch()
    {
        await using var reader = await Agent("reader");
        Assert.Equal(Verdict.Denied, (await reader.SendAsync(Call("reader"))).Verdict);
        await using var other = await Agent("other", "elsewhere");
        await using var writer = await Agent("writer");
        Assert.Equal(Verdict.Denied, (await writer.SendAsync(new("act.own.write@1", "writer"))).Verdict);
        Assert.Equal(Refused, (await other.CallAsync(Call("other"), cancel: until)).Reply?.Message.Kind);
        Assert.Equal(Refused, (await writer.CallAsync(Call("writer", "{}"), cancel: until)).Reply?.Message.Kind);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == AdmissionService.Ask);
    }

    [Fact]
    public async Task Opening_a_helper_cannot_move_a_caller_into_a_repository_that_installed_a_tool()
    {
        await using var outsider = await Agent("other", "elsewhere");
        var forged = Attrs.None.With("kind", "helper").With("session", "child").With("role", "writer")
            .With("place", Value.List(["repositories/garden"]));
        var opened = await outsider.SendAsync(ConfigurationService.OpenConsumer("child", forged));
        Assert.Equal(Verdict.Denied, opened.Verdict);
    }

    [Fact]
    public async Task The_grant_bounds_a_hung_tool_and_releases_its_group()
    {
        var began = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("picker", async (_, ct) =>
        {
            began.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        });
        await using var agent = await Agent("writer");
        var answer = agent.CallAsync(Call("writer"), cancel: until);
        await began.Task.WaitAsync(until);
        var ask = rig.Record().Single(m => m.Message.Kind == AdmissionService.Ask);
        rig.Clock.Now += JsonSerializer.Deserialize<Demand>(ask.Message.Body, JsonSerializerOptions.Web)!.Span!.Value;
        Assert.Equal(Refused, (await answer).Reply?.Message.Kind);
        Assert.Equal(0, rig.Processes.Alive);
    }

    [Fact]
    public async Task A_stop_ends_the_group_while_the_reader_continues_to_answer()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var killed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("picker", async (_, ct) =>
        {
            entered.SetResult();
            using var watch = ct.Register(() => killed.TrySetResult());
            await killed.Task.WaitAsync(until);
            return 0;
        });
        var id = await StartTool();
        await entered.Task.WaitAsync(until);
        await using var second = await Agent("second");
        Assert.Equal(Refused, (await second.CallAsync(Call("second", "{}"), cancel: until)).Reply?.Message.Kind);
        await rig.Call(Stop, id);
        await killed.Task.WaitAsync(until);
        await rig.Until(Rig.Became(id, SessionState.Stopped));
    }

    [Fact]
    public async Task A_stop_during_admission_backoff_cancels_the_owed_program()
    {
        rig.Store.FailOnce(c => c.Messages.Any(m => m.Message.Kind == AdmissionService.Ask &&
            m.Message.Attrs["kind"] == Value.Of(Demand.ProgramKind)), new Rig.Recorded.Busy());
        var id = await StartTool();
        var due = rig.Clock.Now + TimeSpan.FromMilliseconds(100);
        await rig.Clock.UntilWaiting(due, until);
        await rig.Call(Stop, id);
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        rig.Clock.Now = due;
        await using var second = await Agent("second");
        Assert.Equal(Refused, (await second.CallAsync(Call("second", "{}"), cancel: until)).Reply?.Message.Kind);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == AdmissionService.Ask &&
            m.Message.Attrs["kind"] == Value.Of(Demand.ProgramKind));
    }

    [Fact]
    public async Task Transient_failure_before_launch_is_retried_but_a_bad_answer_and_a_resend_do_not_launch_again()
    {
        await using var agent = await Agent("maker");
        rig.Processes.Register("picker", async (io, ct) =>
        {
            await new StreamReader(io.Input).ReadToEndAsync(ct);
            await io.Output.WriteAsync("""{"request":"another","result":"wrong"}"""u8.ToArray(), ct);
            return 0;
        });
        rig.Store.FailOnce(AdmissionService.Ask, new Rig.Recorded.Busy());
        var pending = agent.CallAsync(Call("maker"), cancel: until);
        await rig.Advance(TimeSpan.FromMilliseconds(100), pending);
        var reply = (await pending).Reply;
        Assert.Equal(Refused, reply?.Message.Kind);
        Assert.Equal(reply?.Seq, (await agent.CallAsync(Call("maker"), cancel: until)).Reply?.Seq);
        Assert.Single(rig.Record(), m => m.Message.Kind == HalProtocol.Start);
    }
}
