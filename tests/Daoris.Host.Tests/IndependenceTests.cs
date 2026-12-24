using System.Text;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

// What one session or service does must not cost another its work.
public sealed class IndependenceTests : PluginFixture
{
    [Fact]
    public async Task Independence_a_large_result_is_kept_and_opened_with_the_other_files_while_Copies_is_at_other_work()
    {
        var whole = new string('a', 20000);
        const string Blob = "5770a2aafb9212ae3a2384a6d268936e57ecb0e1";   // git hash-object of those bytes
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("git", async (_, killed) =>
        {
            busy.TrySetResult();
            await release.Task.WaitAsync(killed);
            return 1;
        });
        driver = new("scripted", handsBack: false, acts: [ActClass.Read], output: whole);
        host = WithDriver(FakeClock.Lease);
        var window = await Open();
        var other = window.CallAsync(Request(CopiesService.Browse, "/work") with
            { Body = JsonSerializer.Serialize(new BrowseRequest("/work", null, null, null, new("daoris.json", Mode: "changes")), JsonSerializerOptions.Web) });
        await busy.Task.WaitAsync(bound.Token);

        var id = await StartSession(window);
        var written = await Written(ActOutcome).WaitAsync(TimeSpan.FromSeconds(5));
        var result = JsonElement.Parse(written.Message.Body).GetProperty("result");
        Assert.Equal(Blob, result.GetProperty("blob").GetString());
        var kept = result.GetProperty("kept").GetString()!;
        Assert.Equal(whole, Encoding.UTF8.GetString((await files.ReadAsync(home.Path / kept))!));
        // Nothing opened here waits for Copies either: what Daoris kept, what it was given, and a file of the folder the session works in.
        var row = "session/" + id;
        // A session appears before its result. Inspect only once this window has seen the completed action.
        await Observe(window, rows => rows.SingleOrDefault(r => r.Evidence.IntentSeq is not null && r.Ended is not null), row);
        Task<Views.PressReply> Read(CopyRead read) => Press(window, row, "inspect", read).WaitAsync(TimeSpan.FromSeconds(5));
        var opened = await Read(new($"{written.Seq}", Mode: "artifact"));
        Assert.Equal((null, whole), (opened.Refusal?.Words.Key, opened.Page?.Text));
        var given = await Give(window, "计划.md", "周六"u8.ToArray());
        Assert.Equal("周六", (await Read(new(given.Place))).Page?.Text);
        await files.WriteWholeAsync(FilePath.Parse("/work/notes.md"), "周日"u8.ToArray());
        Assert.Equal("周日", (await Read(new("notes.md"))).Page?.Text);
        // The recorded ID still tells when the file is no longer what the agent saw.
        await files.WriteWholeAsync(home.Path / kept, Encoding.UTF8.GetBytes(whole[..^1] + "b"));
        Assert.Equal("inspect.changed", (await Read(new($"{written.Seq}", Mode: "artifact"))).Refusal?.Words.Key);
        Assert.False(other.IsCompleted);
        release.SetResult();
        await other.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Independence_a_request_an_extension_wrote_badly_is_refused_and_the_sessions_go_on()
    {
        var service = new Attached(Garden);
        driver = new("scripted", handsBack: false);
        await Install("works", service);
        var window = await Open();
        await Joined("garden");
        var id = await StartSession(window);
        await Written(TurnRan);
        var garden = Assert.Single(service.Handles);
        Task<Answer> Keep(string body) => garden.CallAsync(Request(RuntimeProtocol.Keep, id) with { Body = body }).WaitAsync(TimeSpan.FromSeconds(5));
        foreach (var body in (string[])["{", "", "null", "[null]", "[1]", """{"files":["daoris.json"]}"""])
        {
            var answer = await Keep(body);
            Assert.True(answer.Reply?.Message.Kind == Refused, $"{body} was answered {answer.Reply?.Message.Kind ?? answer.Word}");
            Assert.Contains(RuntimeProtocol.Keep, answer.Reply!.Message.Text);
        }
        Assert.Equal("daoris.json", Assert.Single(KeptFile.Read((await Keep("""["daoris.json"]""")).Reply!.Message.Body)).Name);
        // The session it named and another one both take the next words.
        var second = await StartSession(window, "/other");
        foreach (var session in (string[])[id, second])
            Assert.Equal(CarriedOut, (await window.CallAsync(Request(Say, session) with { Body = "go on" }).WaitAsync(bound.Token)).Reply?.Message.Kind);
        await Until(window, () => driver.Turns.Count(t => t.Input.Text == "go on") == 2);
        Assert.False(running.IsCompleted);
        Assert.Empty(faults);
    }
}
