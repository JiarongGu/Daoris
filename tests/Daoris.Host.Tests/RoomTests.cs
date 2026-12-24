using System.Text;
using Daoris.Configuration;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

// A sub-project is a room of a workspace: opened from the window by its two names, gone on with later, and worked in from a conversation too.
public sealed class RoomTests : WorkFixture
{
    const string Birds = "水鸟";

    async Task RoomSetting(string workspace, string words) => await files.WriteWholeAsync(home.Path / Scope.Room(Birds, workspace).File(grants: false),
        Encoding.UTF8.GetBytes($$"""{ "version": 1, "defaults": { "instructions": "{{words}}" } }"""));

    static string Began(Scripted driver) => driver.Starts.Last().Plain + string.Concat(driver.Starts.Last().Window.Select(e => e.Text)) + driver.Turns.Last().Input.Text;

    static (string?, string?, string?) Where(Views.Row row) => (row.Groups!.Workspace, row.Groups.Room, row.Groups.Repository);

    [Fact]
    public async Task A_sub_project_is_opened_by_name_goes_on_after_a_restart_and_is_not_the_one_of_that_name_in_another_workspace()
    {
        await files.CreateFolderAsync(home.Path / "settings/rooms/lake");
        await files.CreateFolderAsync(home.Path / "settings/rooms/garden");
        await RoomSetting("lake", "写给孩子看。");
        await RoomSetting("garden", "写给园丁看。");
        var window = await TwoMakers();
        async Task<Views.Row> Finish(string workspace)
        {
            var opened = await Press(window, "home", "open", new { workspace, room = Birds, brief = "写一份观察提示。" });
            Assert.Null(opened.Refusal);
            return await Shown(window, "task/" + opened.TaskId, t => t.Outcome?.Key == "views.record.done");
        }

        Assert.Contains(Birds, (await Press(window, "home", "open", new { room = Birds, brief = "写一份观察提示。" })).Refusal?.Text);
        var first = await Finish("lake");
        Assert.Equal((("lake", Birds, null), Birds), (Where(first), first.Task!.Room));
        Assert.Equal(("lake", Birds, null), Where(await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + first.Task.Result!.Writer))));
        Assert.Contains("写给孩子看。", Began(alpha));
        Assert.DoesNotContain(Notice, Began(alpha));

        await Quit();
        window = await Open();
        await Finish("lake");
        Assert.Contains(Notice, Began(alpha));
        await Finish("garden");
        Assert.Contains("写给园丁看。", Began(alpha));
        Assert.DoesNotContain("写给孩子看。", Began(alpha));
        Assert.DoesNotContain(Notice, Began(alpha));
    }

    [Fact]
    public async Task A_conversation_in_a_sub_project_hands_work_out_there_or_to_another_one_named()
    {
        var window = await TwoMakers(new TaskCompletionSource().Task, Lake, handsBack: false);
        var talk = await Press(window, "home", "start", new { role = "writer", workspace = "lake", room = Birds, text = "先聊聊周日的安排。" });
        var row = "session/" + talk.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("split") && r.Detail?.Key == "views.state.Replied"));
        Assert.Null((await Press(window, row, "split", new
        {
            children = new object[]
            {
                new { title = "集合", brief = "几点集合？", role = "guide" },
                new { title = "路线", brief = "走哪条路？", role = "guide", workspace = "lake", room = "雨天场" },
                new { title = "天气", brief = "会下雨吗？", role = "guide", workspace = "lake" },
            },
        })).Refusal);
        var parts = await Observe(window, rows => rows.Where(r => r.Task?.Answers == row).OrderBy(r => r.Since).ThenBy(r => r.Id).ToArray() is { Length: 3 } all ? all : null);
        Assert.Equal([("lake", Birds, null), ("lake", "雨天场", null), ("lake", null, null)],
            new[] { "集合", "路线", "天气" }.Select(title => Where(parts.Single(p => p.Text == title))));
    }
}
