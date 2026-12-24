using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Two companions talk of the same evening with the person, and one changes her mind at what the other said (note 153). What she keeps of it names whose
/// words moved her, and is hers alone wherever she works next.</summary>
public sealed class OriginTests : WorkFixture
{
    const string Tired = "忙了一天，终于做完了，有点累。", Rest = "先歇一会儿吧。", Once = "这一下只有一次。", Asked = "听了她的，你怎么想？", Ask = "把刚才那次记下来。";
    const string Kept = "有人累了也先问一句，要不要一起把这一下高兴完。", Why = "我只想着让人歇，听她一说才想起可以先一起高兴。", Hers = "高兴的时候先高兴，别的晚点说。";
    const string Better = "先看人想歇还是想庆祝，再开口。", Whose = "What it came from";

    const string Settings = """
        { "version": 1,
          "companions": { "c-1": { "name": "海棠", "instructions": "先听完再说。" }, "c-2": { "name": "石榴", "instructions": "先给结论。" } },
          "doors": { "learn": { "kind": "act.learn@1", "is": "tool", "input": { "type": "object" } }, "record": { "kind": "act.record@1", "is": "tool", "input": { "type": "object" } } },
          "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] }, "doors": { "hand_back": false, "learn": "allow", "record": "allow" } },
          "roles": { "writer": {}, "guest": { "cast": { "provider": "beta" } } } }
        """;

    static string Given(Scripted agent) => agent.Starts.Last().Plain + "\n" + string.Join("\n", agent.Starts.Last().Window.Select(e => e.Text)) + "\n" + agent.Turns.Last().Input.Text;

    T[] Facts<T>(string kind, Func<Stored, T?> read) where T : class
    {
        using var store = new SqliteStore(Path.Combine(home.Folder, "record.db"));
        return [.. store.Broadcasts(0, long.MaxValue).Where(m => m.Kind == kind).Select(m => read(store.Get(m.Seq)!)).OfType<T>()];
    }

    // The record itself is read once Daoris is closed. While it runs, the window tells what each of them has learned.
    static async Task<BoardLesson[]> Learned(HostWindow window, string session) => [.. (await window.ContextAsync(new(session["session/".Length..]))).Learned!];

    // So many things were said, and nobody is at work on another.
    Task Rests(HostWindow window, string chat, int lines) => Observe(window, rows => rows.Single(r => r.Id == "place/" + chat).Children
        .Select(id => rows.Single(r => r.Id == id)).Count(r => r.Voice is Voice.Person or Voice.Agent && r.Kind == "entry") == lines
        && rows.Single(r => r.Id == chat).Seats is { Count: 2 } seats && seats.All(s => s.Detail?.Key == "views.state.Replied") ? rows : null, chat);

    [Fact]
    public async Task What_changed_her_mind_goes_with_her_under_the_name_of_whoever_said_it()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false);
        alpha.Saying = (_, _) => Rest;
        beta.Saying = (_, _) => Once;
        var asked = await Press(window, "home", "start", new { role = "writer", companion = "c-1", workspace = "lake", text = Tired, others = new[] { new { companion = "c-2", role = "guest" } } });
        Assert.True(asked.Refusal is null, asked.Refusal?.Text);
        var chat = "session/" + asked.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == chat));
        await Rests(window, chat, 3);
        var other = window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == chat).Seats![1].Row;

        // The other says the very same words a second time, to something else.
        Assert.Null((await Press(window, chat, "send", new { text = "明天还有吗？", to = new[] { other["session/".Length..] } })).Refusal);
        await Rests(window, chat, 5);

        // She cannot tell which of the two she means by the words alone, and Daoris names both.
        alpha.Tools = [("learn", new { audience = "companion", text = Kept, why = Why, quotes = new object[] { new { text = "这一下只有一次" }, new { text = "有点累" } } })];
        Assert.Null((await Press(window, chat, "send", new { text = Asked, to = new[] { asked.Session } })).Refusal);
        await Rests(window, chat, 7);
        Assert.Empty(await Learned(window, chat));
        var lines = System.Text.RegularExpressions.Regex.Matches(alpha.Refusal!, @"session/\S+/entry/\d+").Select(m => m.Value).ToArray();
        Assert.Equal(2, lines.Distinct().Count());
        Assert.All(lines, line => Assert.StartsWith(other + "/", line));

        alpha.Tools = [("learn", new { audience = "companion", text = Kept, why = Why, quotes = new object[] { new { text = "这一下只有一次", line = lines[0] }, new { text = "有点累" } } })];
        Assert.Null((await Press(window, chat, "send", new { text = Ask, to = new[] { asked.Session } })).Refusal);
        await Rests(window, chat, 9);
        var kept = Assert.Single(await Learned(window, chat));
        Assert.Equal([("c-2", "石榴", "这一下只有一次", lines[0]), (null, null, "有点累", chat + "/entry/2")],
            kept.Quotes!.Select(q => (q.Companion, q.Named, q.Text, $"session/{q.Session}/entry/{q.Entry}")));
        Assert.Equal(("c-1", "views.lesson.inForce"), (kept.Companion, kept.State.Key));

        // The other keeps her own reading of the same evening. Neither becomes the person's rule or the other's.
        alpha.Tools = [];
        beta.Tools = [("learn", new { audience = "companion", text = Hers, why = "我一直这么想。", quotes = new[] { new { text = "终于做完了" } } })];
        Assert.Null((await Press(window, chat, "send", new { text = Ask, to = new[] { other["session/".Length..] } })).Refusal);
        await Rests(window, chat, 11);
        Assert.Equal((Hers, "c-2"), (await Learned(window, other)).Select(l => (l.Text, l.Companion)).Single());
        beta.Tools = [];

        // Months later: another project, another role and another maker's model.
        await Quit();
        var recorded = Facts(Runtime.Protocol.RuntimeProtocol.Learned, row => JsonSerializer.Deserialize<Lesson>(row.Message.Body, JsonSerializerOptions.Web));
        Assert.Equal([false, false], recorded.Select(l => l.PersonSaid));
        // Each quotation leads back to the very fact that holds the line.
        Assert.All(recorded.SelectMany(l => l.Quotes!), q =>
        {
            var said = Assert.IsType<SessionFact.Entered>(Facts(Runtime.Protocol.RuntimeProtocol.Entered, r => r.Seq == q.Seq ? SessionFact.Read(r.Message) : null).Single());
            Assert.Equal((q.Session, q.Entry), (said.Session, said.Entry.N));
            Assert.Contains(q.Text, said.Entry.Text);
        });
        clock.Now = clock.Now.AddMonths(3);
        window = await Open();
        beta.Tools = [("record", new { lesson = kept.Id })];
        var turns = beta.Turns.Count;
        var later = await Press(window, "home", "start", new { role = "guest", companion = "c-1", workspace = "reed", text = "今天也做完了。" });
        await Until(window, () => beta.Turns.Count == turns + 1);
        var given = Given(beta);
        Assert.Contains(Kept, given);
        Assert.Contains(Whose, given);
        Assert.Matches("石榴 said[^\n]*\n> 这一下只有一次\n", given);
        Assert.Matches("The person said[^\n]*\n> 有点累\n", given);
        Assert.DoesNotContain(Hers, given);
        var row = "session/" + later.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.state.Replied"));
        beta.Tools = [];
        await Quit();
        var page = Facts(Runtime.Protocol.RuntimeProtocol.ActOutcome, r => SessionFact.Read(r.Message) as SessionFact.ActEnded).Last(a => a.Session == later.Session);
        Assert.True(page.End == ActEnd.Done, page.Result.Text);
        var entry = Assert.Single(JsonElement.Parse(page.Result.Text).GetProperty("entries").EnumerateArray());
        var around = entry.GetProperty("around").EnumerateArray().Select(l => (l.GetProperty("text").GetString(), l.TryGetProperty("quoted", out _))).ToArray();
        Assert.Contains((Tired, true), around);
        Assert.Contains((Rest, false), around);
        Assert.Contains((Once, true), around);

        window = await Open();

        // She puts it another way there, keeping where it came from, and later lets it go. The first stays to be read back.
        Assert.Null((await Press(window, row, "learn", new { text = Better, why = "有时候人就是想歇。", replaces = kept.Id })).Refusal);
        var now = await Learned(window, row);
        var mine = now.Single(l => l.Text == Better);
        Assert.Equal(["石榴", null], mine.Quotes!.Select(q => q.Named));
        Assert.Equal("views.lesson.replaced", now.Single(l => l.Text == Kept).State.Key);
        Assert.DoesNotContain(now, l => l.Text == Hers);
        Assert.Null((await Press(window, row, "learn", new { withdraw = true, why = "现在不用提醒自己了。", replaces = mine.Id })).Refusal);
        Assert.DoesNotContain(await Learned(window, row), l => l.State.Key == "views.lesson.inForce");
    }
}
