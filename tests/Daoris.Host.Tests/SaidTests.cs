using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Host.Tests;

// One maker's agent was told something in passing. After Daoris was closed another maker's agent has a word of it to go by, no repository and no task.
public sealed class SaidTests : WorkFixture
{
    const string Guided = """
        { "version": 1,
          "defaults": { "cast": { "provider": "alpha" } },
          "doors": { "record": { "kind": "act.record@1", "is": "tool", "input": { "type": "object" } } },
          "roles": { "writer": {}, "guide": { "cast": { "provider": "beta" }, "doors": { "record": "allow" } } } }
        """;

    // What an agent was given back for each of its own calls, in order.
    JsonElement[] Given(string session)
    {
        using var store = new SqliteStore(Path.Combine(home.Folder, "record.db"));
        return [.. store.Broadcasts(0, long.MaxValue).Where(m => m.Kind == Runtime.Protocol.RuntimeProtocol.ActOutcome).Select(m => SessionFact.Read(store.Get(m.Seq)!.Message))
            .OfType<SessionFact.ActEnded>().Where(a => a.Session == session && a.End == ActEnd.Done && a.Act.Id.StartsWith("tool-", StringComparison.Ordinal))
            .Select(a => JsonElement.Parse(a.Result.Text))];
    }

    static (string?, string?, string?)[] Told(JsonElement page) => [.. page.GetProperty("entries").EnumerateArray()
        .Select(e => (e.GetProperty("note").GetProperty("text").GetString(), e.GetProperty("state").GetString(), e.GetProperty("session").GetString()))];

    [Fact]
    public async Task Another_maker_s_agent_finds_what_the_person_told_the_first_one_and_what_they_changed_after_it()
    {
        const string Asked = "周日带孩子去看水鸟，先聊聊。", First = "北岸吧，七点半集合。", Hasty = "时间不变，改去西岸。", Meant = "时间不变，改去南岸。";
        var busy = new TaskCompletionSource();
        var window = await TwoMakers(machine: Guided, handsBack: false, writerStall: busy.Task);
        async Task<string> Talk(string workspace)
        {
            var opened = await Press(window, "home", "start", new { role = "writer", workspace, text = Asked });
            Assert.Null(opened.Refusal);
            return opened.Session!;
        }
        var (talk, elsewhere) = (await Talk("lake"), await Talk("reed"));
        await Until(window, () => alpha.Turns.Count == 2);
        Assert.Null((await Press(window, "session/" + elsewhere, "send", new { text = "北岸吧，九点集合。" })).Refusal);
        Assert.Null((await Press(window, "session/" + talk, "send", new { text = First })).Refusal);
        Assert.Null((await Press(window, "session/" + talk, "send", new { text = Hasty })).Refusal);
        var waiting = await Observe(window, rows => rows.SingleOrDefault(r => r.Kind == "entry" && r.Text == Hasty), "session/" + talk);
        Assert.Null((await Press(window, "session/" + talk, "revise", new { entry = waiting.Evidence.Entry!.N, text = Meant })).Refusal);
        busy.SetResult();
        await Until(window, () => alpha.Turns.Any(t => t.Input.Text.Contains(Meant)));
        await Quit();

        window = await Open();
        var shown = (await Press(window, "home", "record", new { session = talk })).History!.Entries;
        Assert.Equal([(Meant, "views.said.said"), (Hasty, "views.said.replaced"), (First, "views.said.said"), (Asked, "views.said.said")],
            shown.Select(e => (e.Note!.Text, e.State.Key)));
        beta.Tools = [("record", new { about = "北岸 集合" }), ("record", new { session = talk })];
        var next = await Press(window, "home", "start", new { role = "guide", workspace = "lake", text = "按上次说的集合安排，给家长写条提醒。" });
        await Until(window, () => beta.Turns.Count == 1);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + next.Session && r.Detail?.Key == "views.state.Done"));
        await Quit();
        var given = Given(next.Session!);
        Assert.Equal([(First, "said", talk)], Told(given[0]));
        Assert.Equal([(Meant, "said", talk), (Hasty, "replaced", talk), (First, "said", talk), (Asked, "said", talk)], Told(given[1]));
        Assert.DoesNotContain(given, page => page.GetRawText().Contains(elsewhere) || JsonSerializer.Serialize(page).Contains("九点"));
    }
}
