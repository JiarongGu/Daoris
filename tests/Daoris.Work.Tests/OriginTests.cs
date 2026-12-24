using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// A lesson names what was said that it came from (note 153): which line, whose words, and only words that reached whoever quotes them.
public sealed partial class BoardTests
{
    const string Hurry = "先去北岸，再晚就没有鸟了。", Tea = "先喝杯茶。";

    static string Row(string session, int entry) => $"session/{session}/entry/{entry}";

    static (string? Named, string Line, string Text)[] Quotes(JsonElement lesson) => !lesson.TryGetProperty("quotes", out var quotes) ? []
        : [.. quotes.EnumerateArray().Select(q => (Field(q, "named") ?? Field(q, "author"), Row(Field(q, "session")!, q.GetProperty("entry").GetInt32()), Field(q, "text")!))];

    // 海棠 and 石榴 are asked the same thing at once, and each answers. What 石榴 said reaches 海棠 with the person's next words.
    async Task Circle()
    {
        await Fact(new SessionFact.Requested("talk", "writer", new("lake"), "/desk/own", "", null) { From = Person, Companion = "c-1" });
        await Fact(new SessionFact.Requested("beside", "guest", new("lake"), "/desk/own", "", null) { From = Person, Companion = "c-2", Circle = "talk" });
        await Fact(new SessionFact.Opened("talk", 1, "writer", new(), null, 1) { Named = "海棠" });
        await Fact(new SessionFact.Opened("beside", 1, "guest", new(), null, 1) { Named = "石榴" });
        foreach (var session in (string[])["talk", "beside"])
            await Fact(new SessionFact.Entered(session, new(2, Entry.Message, "周日先做什么？", From: Person) { Seat = "desktop", Round = 7 }));
        await Fact(new SessionFact.Entered("talk", new(3, Entry.Said, Tea)));
        await Fact(new SessionFact.Entered("beside", new(3, Entry.Said, Hurry)));
    }

    Task Hears(int entry, string words) => Fact(new SessionFact.Entered("talk", new(entry, Entry.Message, words, From: Person)
        { Seat = "desktop", Heard = new(0) { Lines = [new("石榴", Hurry, "beside", 3)] } }));

    async Task<string> Refusal(object args, Handle from)
    {
        var answer = await from.CallAsync(new(Act("learn"), "caller") { Request = true, Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(args) }).WaitAsync(until);
        Assert.NotEqual(Done, answer.Reply!.Message.Kind);
        return answer.Reply.Message.Text!;
    }

    [Fact]
    public async Task A_lesson_quotes_only_what_reached_whoever_learned_it_and_keeps_whose_words_they_were()
    {
        await StartRecords();
        await Circle();
        await using var her = await Talker(Events);
        object Learns(params object[] quotes) => new { audience = "companion", text = "先看时候，再坐下。", why = "她一句话点醒了我。", quotes };

        // 石榴 has answered, and nobody has told 海棠 yet.
        Assert.Contains("No line that was heard here", await Refusal(Learns(new { text = Hurry }), her));
        await Hears(4, "> 先喝杯茶。\n\n听了她的，你怎么想？");
        Assert.Contains("was said more than once", await Refusal(Learns(new { text = "先" }), her));
        Assert.Contains("is no line", await Refusal(Learns(new { line = Row("elsewhere", 3) }), her));
        Assert.Contains("its words in text, its line, or both", await Refusal(Learns(new { }), her));
        // The passage the person answers is hers. It stands above their words and is not said by them.
        var learned = await Ask("learn", Learns(new { text = Hurry }, new { text = Tea }, new { line = Row("talk", 4) }, new { text = "周日" }), from: her);
        Assert.Equal([("石榴", Row("beside", 3), Hurry), ("海棠", Row("talk", 3), Tea), (Person, Row("talk", 4), "听了她的，你怎么想？"), (Person, Row("talk", 2), "周日")], Quotes(learned));
        Assert.False(learned.GetProperty("personSaid").GetBoolean());

        // A correction keeps where it came from until it names something else. What it named before can be named again from anywhere she works.
        await Fact(new SessionFact.Requested("far", "scout", new("valley"), "/desk/far", "去谷地看看。", null) { From = Person, Companion = "c-1" });
        await using var later = await Seated("far", [Daoris.Configuration.Scope.Workspace("valley").Name], []);
        var kept = await Ask("learn", new { text = "先看天色，再坐下。", why = "说清楚些。", replaces = Id(learned) }, from: later);
        Assert.Equal(Quotes(learned), Quotes(kept));
        await Fact(new SessionFact.Entered("far", new(3, Entry.Message, "也别太赶。", From: Person) { Seat = "desktop" }));
        var both = await Ask("learn", new { text = "看天色，也别太赶。", why = "又听了一句。", replaces = Id(kept), quotes = new object[] { new { text = Hurry }, new { text = "也别太赶。" } } }, from: later);
        Assert.Equal([("石榴", Row("beside", 3), Hurry), (Person, Row("far", 3), "也别太赶。")], Quotes(both));

        // From any one version she reads them all, each among the lines around what it came from. A colleague at the same place does not.
        var story = Entries(await Ask("record", new { lesson = Id(learned) }, from: later));
        Assert.Equal([Id(both), Id(kept), Id(learned)], story.Select(e => Field(e.GetProperty("lesson"), "id")));
        Assert.Equal([("周日先做什么？", true), (Tea, true), (Hurry, true), ("听了她的，你怎么想？", true)], story[2].GetProperty("around").EnumerateArray()
            .Select(l => (Field(l, "text")!.Split("\n\n")[^1], l.TryGetProperty("quoted", out var quoted) && quoted.GetBoolean())));
        Assert.Contains(story[0].GetProperty("around").EnumerateArray(), l => Field(l, "text") == Tea && !l.TryGetProperty("quoted", out _));
        await using var stranger = await Placed("near", Daoris.Configuration.Scope.Workspace("valley").Name);
        Assert.Empty(Entries(await Ask("record", new { lesson = Id(learned) }, from: stranger)));

        // The person quotes anything said in the chat, one press to several being one line. Letting go can say what it was that ended it.
        await Fact(new SessionFact.Entered("beside", new(4, Entry.Said, "歇一歇也好。")));
        var ended = await Ask("learn", new { session = "talk", withdraw = true, replaces = Id(both), why = "不用再提醒了。",
            quotes = new object[] { new { text = "歇一歇也好" }, new { text = "周日先做什么？" } } }, seat: "desktop");
        Assert.Equal([("石榴", Row("beside", 4), "歇一歇也好"), (Person, Row("talk", 2), "周日先做什么？")], Quotes(ended));
    }

    [Fact]
    public async Task Words_changed_or_taken_back_before_anyone_read_them_are_not_quoted_and_a_new_direction_quotes_the_first_line()
    {
        await Circle();
        await Hears(4, "先去哪儿？");
        await PersonSays("talk", 5, "去南岸。");
        await Fact(new SessionFact.Revised("talk", 5, "去北岸。"));
        await PersonSays("talk", 6, "带上无人机。");
        await Fact(new SessionFact.Unsaid("talk", 6));
        await Fact(new SessionFact.Requested("fork", "writer", new("lake"), "/desk/own", "", null) { From = Person, Companion = "c-1", Origin = new("talk", 4, null) });
        await Fact(new SessionFact.Branched("fork", [new(2, 3, default), new(3, 4, default)]));

        await using var her = await Talker(Events);
        await using var fork = await Seated("fork", [Daoris.Configuration.Scope.Workspace("lake").Name], []);
        Task<JsonElement> Learns(string words, Handle from) => Ask("learn", new { audience = "companion", text = "记着。", why = "y", quotes = new[] { new { text = words } } }, from: from);
        foreach (var gone in (string[])["去南岸。", "带上无人机。"])
            Assert.Contains("No line that was heard here", await Refusal(new { audience = "companion", text = "记着。", why = "y", quotes = new[] { new { text = gone } } }, her));
        Assert.Equal([(Person, Row("talk", 5), "去北岸。")], Quotes(await Learns("去北岸。", her)));
        Assert.Equal([("海棠", Row("talk", 3), Tea)], Quotes(await Learns(Tea, fork)));
        Assert.Equal([("石榴", Row("beside", 3), Hurry)], Quotes(await Learns(Hurry, fork)));
        Assert.Contains("No line that was heard here", await Refusal(new { audience = "companion", text = "记着。", why = "y", quotes = new[] { new { text = "去北岸。" } } }, fork));
    }
}
