using System.Collections.Concurrent;
using System.Text;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Two conversations the person has in two projects hand one piece of work to and fro (note 205), over the whole host and a restart. Neither was
/// started for the other. The agents are scripted, so this proves what each was handed and told, not what a model makes of it.</summary>
public sealed class BetweenConversationsTests : WorkFixture
{
    const string Settings = """
        { "version": 1,
          "defaults": { "cast": { "provider": "alpha" } },
          "roles": { "writer": {}, "guest": { "cast": { "provider": "beta" } } } }
        """;
    const string Sheet = "场地表.xlsx", Checks = "核对.csv";

    static byte[] Book(byte version) => [0x50, 0x4B, 3, 4, version, .. Enumerable.Range(0, 200).Select(n => (byte)(n * 7))];
    static object Kept(KeptFile file) => new { name = file.Name, text = "", file };

    // Where the one file that came with the words is.
    static string Alone(string words, string label) =>
        words.Split('\n').SkipWhile(l => l != $"[Material {label}]").ElementAt(1)["Open the file at ".Length..];

    // What an agent does follows from the words before it, so a restart changes nothing about it.
    static void Plays(Scripted agent, Func<string, (string Said, (string, object)[] Tools)> play) =>
        agent.Saying = (_, _) => play(agent.Turns.Last().Input.Text) is var (said, tools) && (agent.Tools = tools) is not null ? said : "";

    [Fact]
    public async Task What_one_asks_while_the_other_is_busy_outlasts_a_restart_comes_back_once_and_is_asked_on_while_each_goes_on_with_its_own()
    {
        var record = new ConcurrentQueue<Message>();
        committed = record.Enqueue;
        var busy = new TaskCompletionSource();
        var window = await TwoMakers(busy.Task, Settings, handsBack: false, readerHandsBack: false);
        var (first, second, theirs) = (await Give(window, Sheet, Book(1)), await Give(window, Sheet, Book(2)), await Give(window, Sheet, Book(9)));

        async Task<string> Begin(string workspace, string role, string text, KeptFile file) =>
            (await Press(window, "home", "start", new { workspace, role, text, materials = new[] { Kept(file) } })).Session!;
        async Task Say(string id, string text, params object[] materials)
        {
            await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + id && r.Acts.Contains("send") && !r.Acts.Contains("interrupt")));
            var said = await Press(window, "session/" + id, "send", new { text, materials });
            Assert.True(said.Refusal is null, said.Refusal?.Text);
        }
        string[] Heard(Scripted agent, string words) => [.. agent.Turns.Select(t => t.Input.Text).Where(t => t.Contains(words, StringComparison.Ordinal))];
        byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
        void Makes(Scripted agent, string name, byte[] content) =>
            files.WriteWholeAsync(FilePath.Parse(agent.Starts.Last().Folder) / name, content).AsTask().GetAwaiter().GetResult();

        var there = await Begin("reed", "guest", "列对岸自己的清单。", theirs);
        await Until(window, () => beta.Turns.Count == 1);
        (string, object)[] Ask(string text, params string[] materials) => [("ask", new { session = "session:" + there, text, materials })];
        Plays(alpha, words => words.StartsWith("请对岸核", StringComparison.Ordinal) ? ("问了。", Ask("核一下这版。", Sheet))
            : words.StartsWith("场地换了", StringComparison.Ordinal) ? ("又问了。", Ask("换了一版，按这版核。", Sheet))
            : words.StartsWith("按意见改好了", StringComparison.Ordinal) ? ("再问。", Ask("改过了，接着上次的表复核。", "./" + Sheet, Checks))
            : ("知道了。", []));
        (string, object)[] Back(string result, string made)
        {
            Makes(beta, Checks, Bytes(made));
            return [("hand_back", new { result, files = new[] { Checks } })];
        }
        Plays(beta, words => words.Contains("核一下这版。") ? ("第一版少了周日。", [])
            : words.Contains("按这版核。") ? ("交了。", Back("第二版对，见附件。", "周六,5\n"))
            : words.Contains("复核。") ? ("又交了。", Back("改动都对，附件换了。", "周六,5\n周日,3\n"))
            : ("清单接着列。", []));
        var here = await Begin("lake", "writer", "周末的场地在这张表里。", first);
        await Until(window, () => alpha.Turns.Count == 1);

        // The other one is on its own work. Both questions wait there, each with the version its asker had, and Daoris closes before either is read.
        await Say(here, "请对岸核。");
        await Until(window, () => alpha.Results.Count == 1);
        await Say(here, "场地换了。", Kept(second));
        await Until(window, () => alpha.Results.Count == 2);
        Assert.Equal([$"{Sheet}, version 1 (version 2 to the one asked), from person. ", $"{Sheet}, version 2 (version 3 to the one asked), from person. "],
            alpha.Results.Select(r => r[(r.IndexOf(" with ", StringComparison.Ordinal) + 6)..(r.IndexOf(". This is", StringComparison.Ordinal) + 2)]));
        Assert.Single(beta.Turns);
        await Quit();
        beta.BeforeTurn = null;
        window = await Open();

        await Until(window, () => Heard(alpha, "Answer to ").Length == 2);
        string[] asked = [Assert.Single(Heard(beta, "核一下这版。")), Assert.Single(Heard(beta, "按这版核。"))];
        // In the order they were asked, after what it had to do itself.
        Assert.Equal(asked, beta.Turns.Skip(2).Select(t => t.Input.Text));
        Assert.All(asked, words => Assert.StartsWith($"[from session:{here}, ", words));
        Assert.Equal(Book(1), Held(beta, Alone(asked[0], $"{Sheet}, version 2, from person")));
        Assert.Equal(Book(2), Held(beta, Alone(asked[1], $"{Sheet}, version 3, from person")));
        Assert.Equal(Book(9), Held(beta, theirs.Place));
        var came = Heard(alpha, "Answer to ");
        Assert.All(came, words => Assert.Contains($"(for more, ask session \"{there}\")", words));
        Assert.Contains("第一版少了周日。", came[0]);
        Assert.Contains("第二版对，见附件。", came[1]);
        string Place(string words) => words.Split('\n').Single(l => l.StartsWith($"[file {Checks}] ", StringComparison.Ordinal))[$"[file {Checks}] ".Length..];
        Assert.Equal(Bytes("周六,5\n"), Held(alpha, Place(came[1])));

        // Its own draft and what came back go along by name, and the revised file does not replace the one before it.
        Makes(alpha, Sheet, Book(3));
        await Say(here, "按意见改好了。");
        await Until(window, () => Heard(alpha, "Answer to ").Length == 3);
        Assert.Contains($"{Sheet}, version 3 (version 4 to the one asked), from your folder; {Checks}, version 1, from session:{there}. ", alpha.Results.Last());
        var more = Assert.Single(Heard(beta, "复核。"));
        Assert.Equal(Book(3), Held(beta, Scripted.ListedFile(more, Sheet, $"version 4, from session:{here}")));
        Assert.Equal(Bytes("周六,5\n"), Held(beta, Scripted.ListedFile(more, Checks, $"version 1, from session:{there}")));
        var revised = Heard(alpha, "Answer to ")[2];
        Assert.Contains("改动都对，附件换了。", revised);
        Assert.Equal((Encoding.UTF8.GetString(Bytes("周六,5\n周日,3\n")), "周六,5\n"),
            (Encoding.UTF8.GetString(Held(alpha, Place(revised))!), Encoding.UTF8.GetString(Held(alpha, Place(came[1]))!)));

        // The other conversation is still the person's own. What is said there stays there.
        var turns = alpha.Turns.Count;
        await Say(there, "清单写到哪了？");
        await Until(window, () => Heard(beta, "清单写到哪了？").Length == 1);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + there && r.Latest == "清单接着列。"));
        Assert.Equal("清单写到哪了？", beta.Turns.Last().Input.Text);
        Assert.Equal((turns, 3), (alpha.Turns.Count, record.Count(m => m.Kind == RuntimeProtocol.Answered)));
        Assert.Equal((null, null), (alpha.Refusal, beta.Refusal));
        Assert.DoesNotContain(record, m => m.Kind == RuntimeProtocol.Closed);
    }
}
