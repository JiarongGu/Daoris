using Xunit;

namespace Daoris.Host.Tests;

// The person talks with one agent. Work goes out from there and comes back there, through the window, Configuration, Work and Runtime.
public sealed class DirectHandOutTests : WorkFixture
{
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
}
