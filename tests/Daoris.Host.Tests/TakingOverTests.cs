using System.Collections.Concurrent;
using System.Text;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Daoris.Work;
using Xunit;
using Row = Daoris.Views.Row;

namespace Daoris.Host.Tests;

/// <summary>Another model goes on with a conversation whose work is still with others (note 171), over the whole host and a restart. The agents are
/// scripted, so this proves what the one that takes over is told and given, not what a model makes of it.</summary>
public sealed class TakingOverTests : WorkFixture
{
    const string Asked = "先开场还是先等人？", Part = "核对这期的数字。", Back = "都核过了，先等人。";

    [Fact]
    public async Task What_is_out_when_the_model_changes_after_a_restart_is_told_to_the_next_one_and_comes_back_to_it_once()
    {
        var hold = new TaskCompletionSource();
        var record = new ConcurrentQueue<Message>();
        committed = record.Enqueue;
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes("""
            { "version": 1,
              "doors": { "split": { "kind": "act.split@1", "is": "tool", "input": { "type": "object" } } },
              "defaults": { "doors": { "split": "allow" } },
              "roles": { "writer": { "delegates": [ { "role": "guest" } ], "cast": { "provider": "alpha", "next": [ { "provider": "gamma" } ] } },
                "guest": { "cast": { "provider": "beta" } } } }
            """));
        driver = new("alpha", handsBack: false, model: "alpha-model")
        {
            Tools = [("ask", new { role = "guest", text = Asked }), ("split", new { children = new[] { new { role = "guest", title = "数字", brief = Part } } })],
        };
        beta = new("beta", hold.Task, model: "beta-model") { HandBackText = () => Back, Saying = (_, _) => Back };
        var gamma = new Scripted("gamma", handsBack: false, model: "gamma-model");
        host = WithDriver(FakeClock.Lease, beta, gamma);
        var window = await Open();
        var talk = await Press(window, "home", "start", new { workspace = "lake", role = "writer", text = "这期一起做。" });
        var row = "session/" + talk.Session;
        await Until(window, () => beta.Turns.Count == 2);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("move")));
        await Quit();

        window = await Open();
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("move")));
        var moved = await Press(window, row, "move");
        Assert.True(moved.Refusal is null, moved.Refusal?.Text);
        Assert.Null((await Press(window, row, "send", new { text = "刚才分别交给谁了？" })).Refusal);
        await Until(window, () => gamma.Turns.Count == 1);
        Assert.Contains("刚才分别交给谁了？", gamma.Turns.Single().Input.Text);
        Assert.Matches($"(?s)alpha.*Still out.*guest: {Asked}.*split", gamma.Turns.Single().Input.Text);

        hold.SetResult();
        await Until(window, () => gamma.Turns.Count == 3);
        var came = gamma.Turns.Skip(1).Select(t => t.Input.Text).ToArray();
        Assert.All(came, text => Assert.Contains(Back, text));
        Assert.Single(came, text => text.StartsWith("Answer to", StringComparison.Ordinal));
        Assert.Single(alpha.Turns);
        // The part is still the one handed out before the restart, whoever writes it since.
        Assert.Single(record, m => m.Kind == WorkProtocol.Opened);
        Assert.Single(record, m => m.Kind == RuntimeProtocol.Requested && m.Body!.Contains("\"colleague\":true"));
    }

    [Fact]
    public async Task An_effort_picked_for_a_conversation_that_waits_reaches_the_program_it_has_and_only_the_next_words_follow()
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes("""
            { "version": 1, "roles": { "writer": { "cast": { "provider": "alpha", "model": "alpha-model", "effort": "high" } } } }
            """));
        var takes = true;
        driver = new("alpha", handsBack: false, model: "alpha-model")
        {
            Adjusting = (effort, _) => takes ? Task.FromResult(true) : throw new InvalidOperationException($"{effort} needs another plan"),
        };
        host = WithDriver(FakeClock.Lease);
        var window = await Open();
        var row = "session/" + (await Press(window, "home", "start", new { workspace = "lake", role = "writer", text = "先写开头。" })).Session;
        Task<Row> Rests(string effort) => Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("move")
            && r.Evidence.Resolved?.Effort == effort && r.Evidence.Opening?.Cast == new Cast("alpha", "alpha-model", effort)));
        await Until(window, () => driver.Turns.Count == 1);
        await Rests("high");

        Assert.Equal("views.done.move", (await Press(window, row, "move", new { provider = "alpha", model = "alpha-model", effort = "low" })).Outcome?.Key);
        Assert.Equal(("views.state.Replied", Scripted.Said), (await Rests("low")) is var low ? (low.Detail?.Key, low.Latest) : default);
        takes = false;
        var refused = (await Press(window, row, "move", new { provider = "alpha", model = "alpha-model", effort = "max" })).Refusal;
        Assert.Equal("views.moveRefused", refused?.Words.Key);
        Assert.Contains("max needs another plan", refused?.Text);
        Assert.Null((await Press(window, row, "send", new { text = "再写中段。" })).Refusal);

        await Until(window, () => driver.Turns.Count == 2);
        await Rests("low");
        Assert.Contains("再写中段。", driver.Turns.Last().Input.Text);
        Assert.Equal(["low", "max"], driver.Efforts);
        Assert.Single(driver.Starts);
    }

    // Nobody is next in the role, and the maker the conversation began with is taken away in the middle of it. The person picks by name all the way.
    [Fact]
    public async Task The_person_picks_the_effort_then_another_maker_and_goes_on_after_the_first_one_is_gone_for_good()
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes("""
            { "version": 1, "roles": { "writer": { "instructions": "Keep the lake's tone.", "cast": { "provider": "alpha", "model": "alpha-model", "effort": "high" } } } }
            """));
        var first = driver = new("alpha", handsBack: false, model: "alpha-model");
        beta = new("beta", handsBack: false, model: "beta-model");
        var gamma = new Scripted("gamma", handsBack: false, model: "gamma-model");
        host = WithDriver(FakeClock.Lease, beta, gamma);
        var window = await Open();
        var row = "session/" + (await Press(window, "home", "start", new { workspace = "lake", role = "writer", text = "先写开头。" })).Session;
        Task<Row> Rests(Cast on) => Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("move") && r.Evidence.Opening?.Cast == on));
        await Until(window, () => first.Turns.Count == 1);
        await Rests(new("alpha", "alpha-model", "high"));

        Assert.Equal("views.done.move", (await Press(window, row, "move", new { provider = "alpha", model = "alpha-model", effort = "low" })).Outcome?.Key);
        // Its last answer stands as it did.
        Assert.Equal(("views.state.Replied", Scripted.Said), (await Rests(new("alpha", "alpha-model", "low"))) is var low ? (low.Detail?.Key, low.Latest) : default);
        Assert.Single(first.Turns);
        var unknown = (await Press(window, row, "move", new { provider = "delta", model = "delta-model" })).Refusal;
        Assert.Equal("views.moveRefused", unknown?.Words.Key);
        Assert.Contains("delta/delta-model has no driver here", unknown?.Text);
        Assert.Null((await Press(window, row, "move", new { provider = "beta", model = "beta-model" })).Refusal);
        await Rests(new("beta", "beta-model"));
        Assert.Null((await Press(window, row, "send", new { text = "再写中段。" })).Refusal);
        await Until(window, () => beta.Turns.Count == 1);
        await Rests(new("beta", "beta-model"));
        await Quit();

        // Neither of the two that worked here is installed any more.
        driver = new("gamma", handsBack: false, model: "gamma-model");
        host = WithDriver(FakeClock.Lease);
        window = await Open();
        Assert.Null((await Press(window, row, "send", new { text = "最后收个尾。" })).Refusal);
        var stopped = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Evidence.Why is not null));
        Assert.Equal(("views.needDriver", true), (stopped.Evidence.Reason?.Key, stopped.Acts.Contains("move")));
        Assert.Equal("最后收个尾。", Assert.Single(stopped.Queue!).Text);

        Assert.Null((await Press(window, row, "move", new { provider = "gamma", model = "gamma-model", effort = "" })).Refusal);

        await Until(window, () => driver.Turns.Count == 1);
        var start = driver.Starts.Single();
        Assert.Contains("最后收个尾。", driver.Turns.Single().Input.Text);
        Assert.Equal(["先写开头。", Scripted.Said, "再写中段。", Scripted.Said], start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Contains("Keep the lake's tone.", start.Window.Single(e => e.Kind == Entry.Instructions).Text);
        Assert.Equal(new Cast("gamma", "gamma-model"), start.Cast);
        Assert.Equal((first.Starts.First().Folder, first.Starts.First().Session), (start.Folder, start.Session));
    }
}
