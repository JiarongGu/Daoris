using System.Text.Json.Nodes;
using Daoris.Configuration;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class ContextTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void Assembly_puts_the_pins_first_and_counts_the_delivered_entries_against_the_models_remaining_window(int reserve, bool over)
    {
        Entry[] entries = [new(1, Entry.Message, "道衍"), new(2, Entry.Said, "outside"), new(3, Entry.Brief, "build"),
            new(4, Entry.Instructions, "read"), new(5, Entry.Said, "done", Tokens: 7)];
        var card = new Scripted(Rig.Provider).Describe();

        var window = Window.Assemble(entries, [1, 3, 4, 5], card.Resolve("small")!.Window - reserve);

        Assert.Equal([(4, true), (3, true), (1, false), (5, false)], window.Entries.Select(e => (e.N, e.Pinned)));
        Assert.Equal((12L, 12 - reserve, over), (window.Fill, window.Limit, window.Over));
    }

    [Fact]
    public void Plain_keeps_the_call_with_its_result()
    {
        var result = new Entry(3, Entry.ActResult, "ok", Act: new(1, 2, "a")) { Call = new(ActClass.Run, null, "make", ActEnd.Done) };
        var window = Window.Assemble([new(1, Entry.Instructions, "read"), new(2, Entry.Brief, "build"), result], [1, 2, 3], 100);

        Assert.Equal("[instructions]\nread\n\n[brief]\nbuild\n\n[call 1/2/a run]\nmake\n[result 1/2/a done]\nok", window.Plain());
    }

    [Fact]
    public async Task A_brief_past_the_limit_fails_before_the_driver_opens()
    {
        var driver = new Scripted(Rig.Provider);
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending) { Reserve = 11 }, driver);
        var (id, _) = await rig.Start("build it", new Cast(Rig.Provider, "small"));

        var read = await rig.Until(Rig.Written(Closed, id));

        Assert.Contains("limit", Rig.Body(read[^1])["failed"]!.GetValue<string>());
        Assert.Empty(driver.Starts);
    }

    [Fact]
    public async Task A_cold_resume_gives_native_turns_with_the_call_and_result_and_the_doors_beside_them()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run]);
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["doors"]!["build"] = new JsonObject { ["kind"] = Act("build"), ["is"] = "tool" };
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        var start = await Reopen(rig, id, driver);

        Assert.Null(start.Mark);
        Assert.Equal(Act("build"), Assert.Single(start.Doors).Value.Kind);
        Assert.Equal([Entry.Instructions, Entry.Brief, Entry.Said, Entry.ActResult], start.Window.Select(e => e.Kind));
        var result = start.Window[^1];
        Assert.Equal((Assert.Single(driver.Happened), "Run it", Scripted.Output), (result.Act, result.Call?.Input, result.Text));
    }

    [Fact]
    public async Task A_warm_reopen_sends_only_the_entries_after_the_mark_and_context_remembers_each_window_across_restart()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true);
        var policy = new Policy(1, Rig.Ending) { Reserve = 10 };
        await using var first = await Rig.Open(policy, driver);
        var (id, _) = await first.Start("build it", new Cast(Rig.Provider, "asked"));
        await first.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await first.Call(Stop, id);
        await using var rig = await first.Restart(driver, policy);

        await ResumeAndWait(rig, id);

        var warm = driver.Starts.Last();
        Assert.Equal("mark", warm.Mark);
        Assert.Equal([Entry.Brief, Entry.Said], warm.Window.Select(e => e.Kind));
        var view = Rig.Body((await rig.Call(Context, id)).Reply!);
        var entries = view["entries"]!.AsArray();
        Assert.Equal(["configuration", "person", "agent"], entries.Select(e => e!["author"]!.GetValue<string>()));
        Assert.Equal(["instructions", "brief", "text"], entries.Select(e => e!["source"]!.GetValue<string>()));
        Assert.Equal(7, entries[^1]!["size"]!.GetValue<int>());
        Assert.Equal((9, 32_000 - policy.Reserve), (view["fill"]!.GetValue<int>(), view["limit"]!.GetValue<int>()));
        var runs = view["runs"]!.AsArray();
        Assert.Equal([(1, "cold", 1), (2, "warm", 3)], runs.Select(r =>
            (r!["run"]!.GetValue<int>(), r["how"]!.GetValue<string>(), r["window"]![0]!["last"]!.GetValue<int>())));
        Assert.Equal(warm.Window[0].N, runs[^1]!["sent"]![0]!["first"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_changed_model_in_the_settings_or_on_the_card_leaves_the_previous_mark_behind(bool settingsChanged)
    {
        var previous = new Scripted(Rig.Provider, handsBack: false, resumes: true, model: "previous");
        var settings = JsonNode.Parse(Rig.Machine())!;
        if (settingsChanged) settings["defaults"]!["cast"]!["model"] = "asked";
        await using var first = await Rig.Open(settings.ToJsonString(), drivers: previous);
        var (id, _) = await first.Start("build it");
        await first.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true);
        await using var rig = await first.Restart(driver);

        await rig.Call(Say, id, "again");
        var read = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        var start = driver.Starts.Last();
        Assert.Null(start.Mark);
        Assert.Equal(driver.Describe().Models[0].Name, start.Cast.Model);
        Assert.Equal(start.Cast.Model, Rig.Body(read.Single(Rig.Written(RunOpened, id)))["cast"]!["model"]!.GetValue<string>());
        Assert.Equal(["", "build it", Scripted.Said], start.Window.Select(e => e.Text));
        Assert.Equal("again", driver.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_refused_mark_reopens_cold_with_the_whole_plain_rendering_once()
    {
        var driver = new Scripted(Rig.Provider, breaks: Scripted.RefusesMark, handsBack: false, resumes: true, plain: true);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        var start = await Reopen(rig, id, driver);

        Assert.Equal([null, "mark", null], driver.Starts.Select(s => s.Mark));
        Assert.Empty(start.Window);
        Assert.Equal($"[instructions]\n\n\n[brief]\nbuild it\n\n[text]\n{Scripted.Said}", start.Plain);
    }

    static async Task<RunStart> Reopen(Rig rig, string id, Scripted driver)
    {
        await rig.Call(Stop, id);
        await ResumeAndWait(rig, id);
        return driver.Starts.Last();
    }

    static async Task ResumeAndWait(Rig rig, string id)
    {
        var resumed = await rig.Call(Resume, id);
        await rig.Until(m => m.Seq > resumed.Reply!.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));
    }
}
