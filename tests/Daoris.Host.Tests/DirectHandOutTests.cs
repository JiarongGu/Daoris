using System.Text.Json;
using Xunit;

namespace Daoris.Host.Tests;

// The person talks with one agent. Work goes out from there and comes back there, through the window, Configuration, Work and Runtime.
public sealed class DirectHandOutTests : WorkFixture
{
    [Theory]
    [InlineData("send")]
    [InlineData("note")]
    public async Task The_guide_hears_the_correction_before_returning_the_part(string action)
    {
        var away = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = await TwoMakers(away.Task, Lake, handsBack: false);
        beta.HandBackText = () => beta.Turns.Count == 1 ? "North shore" : "East shore";
        var talk = await Press(window, "home", "start", new { role = "writer", workspace = "lake", text = "Plan a trip." });
        var row = "session/" + talk.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("split")));
        var sent = await Press(window, row, "split", new { children = new[] { new { title = "Meeting", brief = "Where?", role = "guide" } } });
        Assert.Null(sent.Refusal);
        await Until(window, () => beta.Turns.Count == 1);
        var lead = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Sessions?.Count == 1 && r.Children.Count == 1));
        var writer = Assert.Single(lead.Sessions!);
        var target = action == "send" ? writer : Assert.Single(lead.Children);
        const string extra = "Meet on the east side instead";
        Assert.Null((await Press(window, target, action, new { text = extra })).Refusal);
        await Observe(window, rows => rows.FirstOrDefault(r => r.Text?.Contains(extra) == true), writer);
        away.SetResult();
        await Until(window, () => alpha.Turns.Count >= 2);
        Assert.Single(beta.Starts);
        Assert.Equal(2, beta.Turns.Count);
        Assert.Contains(extra, beta.Turns.Last().Input.Text);
        Assert.Contains("East shore", alpha.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task The_person_hands_work_out_of_a_conversation_and_talks_on_until_the_answer_comes_back_there()
    {
        var away = new TaskCompletionSource();
        var window = await TwoMakers(away.Task, Lake, handsBack: false);
        beta.HandBackText = () => "五点四十前到北岸。";
        var talk = await Press(window, "home", "start", new { role = "writer", workspace = "lake", text = "周日带孩子去看水鸟，先聊聊。" });
        var row = "session/" + talk.Session;
        await Until(window, () => alpha.Turns.Count == 1);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("split") && r.Detail?.Key == "views.state.Replied"));

        // A text typed or dropped into the box goes along under its name, as it does from a task.
        var sent = await Press(window, row, "split", new
        {
            materials = new[] { new { name = "潮汐.txt", text = "低潮 05:40，北岸" } },
            children = new[] { new { title = "集合时间", brief = "几点到、在哪一岸？", role = "guide", materials = new[] { "潮汐.txt" } } },
        });
        Assert.Null(sent.Refusal);
        await Until(window, () => beta.Turns.Count == 1);
        Assert.Contains("低潮 05:40，北岸", Said(beta));
        var waiting = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Sessions?.Count == 1));
        Assert.Equal(("views.state.WaitingOnTeam", true), (waiting.Detail?.Key, waiting.Acts.Contains("send")));
        var opened = window.Open(new(row)).Snapshot!.Rows;
        var part = opened.Single(r => r.Id == Assert.Single(waiting.Children));
        Assert.Equal((row, row, Views.Voice.Person, "lake"), (part.Answers, part.Task!.Answers, part.Voice, part.Task.Workspace));
        Assert.Equal([row], opened.Single(r => r.Id == "sessions").Children);

        Assert.Null((await Press(window, row, "send", new { text = "要带望远镜吗？" })).Refusal);
        await Until(window, () => alpha.Turns.Count == 2);
        away.SetResult();
        await Until(window, () => alpha.Turns.Count == 3);
        var home = alpha.Turns.Last().Input.Text;
        Assert.Contains("五点四十前到北岸。", home);
        Assert.Contains("几点到、在哪一岸？", home);
        // Only the agent reads the instructions on the return. The window follows the recorded offer.
        var receipt = Assert.Single(window.Open(new(row)).Snapshot!.Rows, r => r.Evidence.Entry?.From == "service:work");
        Assert.Equal("五点四十前到北岸。", receipt.Text);
        Assert.Equal(("guide", "lake"), (receipt.Groups?.Role, receipt.Groups?.Workspace));
        // It was the same agent in the same conversation throughout, and nobody else read or judged the answer.
        Assert.Equal((1, 1), (alpha.Starts.Select(s => s.Session).Distinct().Count(), beta.Turns.Count));
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.state.Replied"));
        Assert.Contains(window.Open(new(row)).Snapshot!.Rows, r => r.Voice == Views.Voice.Other && r.Text?.Contains("五点四十前到北岸。") == true);
    }

    [Fact]
    public async Task What_the_agent_hands_out_itself_comes_back_to_its_conversation_after_daoris_was_closed()
    {
        var window = await TwoMakers(new TaskCompletionSource().Task, Lake, handsBack: false);
        beta.HandBackText = () => "五点四十前到北岸。";
        alpha.Tools = [("split", new { children = new[] { new { title = "集合时间", brief = "几点到、在哪一岸？", role = "guide" }, new { title = "观鸟点", brief = "几点能看到、站哪一岸？", role = "guide" } } })];
        var talk = await Press(window, "home", "start", new { role = "writer", workspace = "lake", text = "周日带孩子去看水鸟，时间你去问。" });
        await Until(window, () => beta.Turns.Count == 2);
        alpha.Tools = [];
        await Quit();
        beta.BeforeTurn = null;

        window = await Open();
        await Until(window, () => alpha.Turns.Count > 1 && alpha.Turns.Last().Input.Text.Contains("五点四十前到北岸。"));
        Assert.Equal([talk.Session!], alpha.Starts.Select(s => s.Session).Distinct());
        var place = "session/" + talk.Session;
        var parts = await Observe(window, rows => rows.Where(r => r.Answers == place && r.Detail?.Key == "views.now.done").ToArray() is { Length: 2 } done ? done : null);
        Assert.All(parts, part => Assert.Null(part.Voice));
        // Both answered in the same words from the same place. Each line still says whose answer it brought.
        var lines = await Observe(window, rows => rows.Where(r => r.Evidence.Entry?.From == "service:work").ToArray() is { Length: 2 } told ? told : null, place);
        Assert.All(lines, line => Assert.Equal("五点四十前到北岸。", line.Text));
        Assert.Equal(parts.Select(p => new Views.ReturnedResult(p.Id, p.Task!.Result!.Writer)).OrderBy(r => r.Task), lines.Select(l => l.Returned!).OrderBy(r => r.Task));
    }

    // Every press is one the Settings page makes. The person made the roles, so no starter came, and there is no repository anywhere.
    [Fact]
    public async Task From_an_empty_home_Settings_alone_lets_a_role_give_another_project_a_task_and_takes_that_back_while_they_talk()
    {
        var away = new TaskCompletionSource();
        var window = await TwoMakers(away.Task, """{ "version": 1 }""", handsBack: false);
        beta.HandBackText = () => "五点四十前到北岸。";
        async Task<string> Save(string kind, string[] path, object value)
        {
            var view = (await Press(window, "settings", "read", new { scope = "machine" })).Settings!;
            var saved = await Press(window, "settings", "write",
                new { scope = "machine", revision = view.Revision, replaces = view.Hash, source = view.Text, kind, path, text = JsonSerializer.Serialize(value) });
            Assert.True(saved.InForce, saved.Refusal?.Text);
            return (await Press(window, "settings", "read", new { scope = "machine" })).Settings!.Text;
        }
        await Save("cast", ["roles", "host", "cast"], new { cast = new { provider = "alpha" }, next = Array.Empty<object>() });
        await Save("cast", ["roles", "guide", "cast"], new { cast = new { provider = "beta" }, next = Array.Empty<object>() });
        var file = await Save("handing", ["roles", "host", "delegates"], new { delegates = new[] { new { role = "guide", workspace = "mountain" } }, split = "allow" });
        Assert.DoesNotContain("act.", file);

        object Asks(string brief) => new { children = new[] { new { title = "集合时间", brief, role = "guide", workspace = "mountain" } } };
        alpha.Tools = [("split", Asks("几点到、在哪一岸？"))];
        var talk = await Press(window, "home", "start", new { role = "host", workspace = "lake", text = "周日去山里，时间你去问。" });
        var row = "session/" + talk.Session;
        await Until(window, () => beta.Turns.Count == 1);
        // The same choice lets it pass a change on to whoever is at work, and nobody is asked.
        const string Change = "改到下周日，按那天的时间写。";
        var given = await Observe(window, rows => rows.SingleOrDefault(r => r.Answers == row));
        alpha.Tools = [("redirect", new { task = given.Id["task/".Length..], text = Change })];
        Assert.Null((await Press(window, row, "send", new { text = "改到下周日，请他们一起改。" })).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == given.Id && r.Task!.Notes.Any(n => n.Text == Change)));
        alpha.Tools = [];
        away.SetResult();
        await Until(window, () => Said(beta).Contains(Change) && alpha.Turns.Last().Input.Text.Contains("五点四十前到北岸。"));
        var part = await Observe(window, rows => rows.SingleOrDefault(r => r.Answers == row && r.Detail?.Key == "views.now.done"));
        Assert.Equal(("mountain", "guide"), (part.Task!.Workspace, part.Task.Role));
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.state.Replied"));

        // The program at work still has the tool. What it sends is judged by the settings as they are now.
        var turns = beta.Turns.Count;
        await Save("", ["roles", "host", "doors", "split"], false);
        alpha.Tools = [("split", Asks("回程几点？"))];
        Assert.Null((await Press(window, row, "send", new { text = "回程也问一下。" })).Refusal);
        await Until(window, () => alpha.Refusal is not null);
        Assert.Equal(turns, beta.Turns.Count);
    }
}
