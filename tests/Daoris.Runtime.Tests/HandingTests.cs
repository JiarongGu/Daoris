using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

// Files go along with a question and come back with its answer (note 180), also to someone at work in a folder of their own.
public sealed class HandingTests
{
    const string Team = """
        {
          "version": 1,
          "defaults": { "cast": { "provider": "scripted" } },
          "roles": { "builder": { "delegates": [{ "role": "reviewer" }] }, "reviewer": { "cast": { "provider": "second" } } }
        }
        """;
    const string Draft = "草稿.md", Notes = "批注.md";

    // The reviewer still has its turn after a call, as any agent does.
    readonly Scripted builder = Held(), reviewer = new("second", new TaskCompletionSource().Task, Scripted.NoYield, handsBack: false);

    static async Task<string> Begin(Rig rig, string role, string folder, params KeptFile[] files)
    {
        var start = rig.Starting("Go.", role: role, folder: folder);
        if (KeptFile.Write(files) is { } given) start = start with { Attrs = start.Attrs.With(FilesAttr, given) };
        var id = ((Value.Text)(await rig.Window.CallAsync(start).WaitAsync(Patience.Token)).Reply!.Message.Attrs["session"]!).V;
        await rig.Ran(id, 1);
        return id;
    }

    static void Calls(Scripted driver, int turn, string door, object arguments) => driver.Current.Report(
        driver.Starts.Last().Doors[door].Propose(new(driver.Starts.Last().Run, turn, door), door, JsonSerializer.SerializeToElement(arguments)));

    static async Task Write(Rig rig, string folder, string name, string text)
    {
        await rig.Files.CreateFolderAsync(FilePath.Parse(folder));
        await rig.Files.WriteWholeAsync(FilePath.Parse(folder) / name, System.Text.Encoding.UTF8.GetBytes(text));
    }

    // What the file named so in the words holds in this folder.
    static async Task<string?> Opened(Rig rig, string folder, string words, string heading)
    {
        var line = words.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(line >= 0, $"{heading} is not in:\n{words}");
        var place = words[words.IndexOf(KeptFile.Placed + "/", line, StringComparison.Ordinal)..].Split('\n')[0];
        return await rig.Files.ReadAsync(FilePath.Parse(folder) / place) is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes) : null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Someone_at_work_elsewhere_gets_the_file_as_it_was_gives_one_back_and_goes_on_with_its_own_conversation(bool restarts)
    {
        const string Here = "/work/here", There = "/work/there", Answer = "第二行要改。";
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        await Write(rig, There, Notes, "改这里");
        var target = await Begin(rig, "reviewer", There);
        await rig.Yield(target, reviewer.Current);
        await Write(rig, Here, Draft, "第一稿");
        var id = await Begin(rig, "builder", Here);

        Calls(builder, 1, Session.Ask, new { text = "看看草稿。", session = target, materials = new[] { "./" + Draft } });
        var asked = (await rig.Input(target, 2, reviewer)).Text;
        await Write(rig, Here, Draft, "第二稿");
        Assert.StartsWith(Rig.From(id, "看看草稿。\n\n[Material"), asked);
        Assert.Equal("第一稿", await Opened(rig, There, asked, $"[Material {Draft}, version 1, from session:{id}]"));
        await rig.Yield(id, builder.Current);

        Calls(reviewer, 2, Session.HandBack, new { result = Answer, files = new[] { Notes } });
        await rig.Until(Rig.Written(ActOutcome, target));
        // What was handed back is on record, so losing the program before the turn ends loses nothing of the answer.
        await using var again = restarts ? await rig.Restart() : null;
        var now = again ?? rig;
        if (restarts) await now.Ran(target, 3);
        reviewer.Current.Text("交了。");
        reviewer.Current.End("yielded");
        var came = (await now.Input(id, 2, builder)).Text;
        Assert.Contains($"ask session \"{target}\")\n{Answer}\n[file {Notes}] ", came);
        Assert.DoesNotContain("交了。", came);
        Assert.Equal("改这里", await Opened(now, Here, came, $"[file {Notes}]"));
        Assert.DoesNotContain(now.Record(), Rig.Written(Closed, target).Invoke);
        if (restarts) return;

        // Its own file is another version now, and the one it was given back goes along by its name.
        Calls(builder, 2, Session.Ask, new { text = "改好了吗？", session = target, materials = new[] { "./" + Draft, Notes } });
        var more = (await rig.Input(target, 3, reviewer)).Text;
        async Task<string?> Read(string name, string label) =>
            await rig.Files.ReadAsync(FilePath.Parse(There) / Scripted.ListedFile(more, name, label)) is { } bytes
                ? System.Text.Encoding.UTF8.GetString(bytes) : null;
        Assert.Equal("第二稿", await Read(Draft, $"version 2, from session:{id}"));
        Assert.Equal("改这里", await Read(Notes, $"version 1, from session:{target}"));
        // An answer in words is the last ones said, not what was handed back before.
        reviewer.Current.Text("好了。");
        reviewer.Current.End("yielded");
        Assert.EndsWith("\n好了。", (await rig.Input(id, 3, builder)).Text);
    }

    [Fact]
    public async Task A_file_the_asker_does_not_have_asks_nobody_and_what_it_was_given_goes_on_under_its_name_before_one_of_its_folder()
    {
        const string Here = "/work/here", Table = "表.xlsx";
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        Task<KeptFile> Keep(byte n) =>
            KeptFile.KeepAsync(new HalClient(rig.Window), Rig.Home, Table, new byte[] { 0x50, n }, rig.Clock.Now + FakeClock.Lease, Patience.Token);
        var (first, second) = (await Keep(1), await Keep(2));
        await Write(rig, Here, Table, "mine");
        await Write(rig, Here + "/out", Draft, "draft");
        var id = await Begin(rig, "builder", Here, first, second);

        async Task<Message> Kept(params string[] names) => (await rig.Work.CallAsync(new(RuntimeProtocol.Keep, id)
            { Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(names) }).WaitAsync(Patience.Token)).Reply!.Message;
        var kept = KeptFile.Read((await Kept(Table, Table + ", version 1", first.Place, "./" + Table)).Body);
        Assert.Equal([second.Path, first.Path, first.Path], kept.Take(3).Select(f => f.Path));
        Assert.Equal("mine"u8.ToArray(), await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / kept[3].Path));

        var after = rig.Record()[^1].Seq;
        Calls(builder, 1, Session.Ask, new { text = "行吗？", role = "reviewer", materials = new[] { Table, "合同.pdf" } });
        var why = Rig.Body((await rig.Until(Rig.Written(ActOutcome, id), after))[^1])["result"]!["text"]!.GetValue<string>();
        Assert.Contains("there is no 合同.pdf", why);
        Assert.Contains($"{Table}, version 1; {Table}, version 2", why);
        Assert.Contains("is a folder", (await Kept("out")).Text);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == QuestionSent || m.Message.Kind == Requested && Rig.Body(m)["parent"] is not null);
    }

    // The version the words give the one file that came with them.
    static int Version(string words, string name) =>
        int.Parse(System.Text.RegularExpressions.Regex.Match(words, $@"\[Material {System.Text.RegularExpressions.Regex.Escape(name)}, version (\d+)").Groups[1].Value);

    static async Task<Message> Kept(Rig rig, string id, params string[] names) => (await rig.Work.CallAsync(new(RuntimeProtocol.Keep, id)
        { Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(names) }).WaitAsync(Patience.Token)).Reply!.Message;

    static Task<KeptFile> Give(Rig rig, string name, string text) => KeptFile.KeepAsync(new HalClient(rig.Window), Rig.Home, name,
        System.Text.Encoding.UTF8.GetBytes(text), rig.Clock.Now + FakeClock.Lease, Patience.Token);

    static async Task<string> Text(Rig rig, KeptFile file) => System.Text.Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / file.Path))!);

    // Both wait behind what the one asked is doing, and Daoris may close before either is read. Each has to be told apart there whenever it is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_versions_asked_about_while_someone_is_busy_reach_them_once_each_under_their_own_number_and_say_who_asks(bool restarts)
    {
        const string Here = "/work/here", There = "/work/there";
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        await Write(rig, Here, Draft, "第一稿");
        await Write(rig, There, Notes, "自己的活");
        var target = await Begin(rig, "reviewer", There);
        var id = await Begin(rig, "builder", Here);
        Calls(builder, 1, Session.Ask, new { text = "看第一稿。", session = target, materials = new[] { "./" + Draft } });
        await rig.Until(Rig.Written(QuestionSent, id));
        await Write(rig, Here, Draft, "第二稿");
        await using var again = restarts ? await rig.Restart() : null;
        var now = again ?? rig;
        // The one asked goes on with its own work first. That is its second turn after a restart.
        var turn = restarts ? 2 : 1;
        await now.Ran(target, turn);
        var before = (await now.SayAndRun(id, "改了，再问一次。", 2)).Seq;
        Calls(builder, 2, Session.Ask, new { text = "改了，看第二稿。", session = target, materials = new[] { "./" + Draft } });
        await now.Until(Rig.Written(QuestionSent, id), before);

        reviewer.Current.End("yielded");
        var first = (await now.Input(target, turn + 1, reviewer)).Text;
        reviewer.Current.Text("第一稿少了日期。");
        reviewer.Current.End("yielded");
        var second = (await now.Input(target, turn + 2, reviewer)).Text;
        reviewer.Current.Text("第二稿可以。");
        reviewer.Current.End("yielded");
        Assert.Equal(("第一稿", "第二稿"), (await Opened(now, There, first, $"[Material {Draft}"), await Opened(now, There, second, $"[Material {Draft}")));
        Assert.Equal((1, 2), (Version(first, Draft), Version(second, Draft)));
        Assert.All((string[])[first, second], words => Assert.StartsWith($"[from session:{id}, ", words));
        // By the numbers it was told, whoever has them hands on the very files.
        var kept = KeptFile.Read((await Kept(now, target, Draft + ", version 1", Draft + ", version 2")).Body);
        Assert.Equal(["第一稿", "第二稿"], await Task.WhenAll(kept.Select(f => Text(now, f))));
        // Each answer comes back once, under the question it is for, and nobody was told that no answer came.
        await now.Until(m => Rig.Written(Answered, id)(m) && Rig.Body(m)["input"]!["text"]!.GetValue<string>().EndsWith("第二稿可以。"));
        var asked = now.Record().Where(Rig.Written(ActOutcome, id)).Select(m => Rig.Body(m)["question"]?.GetValue<long>()).OfType<long>().ToArray();
        Assert.Equal([$"Answer to {asked[0]} (for more, ask session \"{target}\")\n第一稿少了日期。", $"Answer to {asked[1]} (for more, ask session \"{target}\")\n第二稿可以。"],
            now.Record().Where(Rig.Written(Answered, id)).Select(m => Rig.Body(m)["input"]!["text"]!.GetValue<string>()));
    }

    // One has a table of its own under the name. Two questions in one breath are numbered before either is read.
    [Fact]
    public async Task Whoever_asks_is_told_which_of_its_versions_went_under_which_number()
    {
        const string Here = "/work/here", There = "/work/there", Table = "表.xlsx";
        var asker = new Scripted("scripted", new TaskCompletionSource().Task, Scripted.NoYield, handsBack: false);
        await using var rig = await Rig.Open(Team, null, asker, reviewer);
        await Write(rig, There, Notes, "自己的活");
        var target = await Begin(rig, "reviewer", There, await Give(rig, Table, "对岸的表"));
        var id = await Begin(rig, "builder", Here, await Give(rig, Table, "旧表"), await Give(rig, Table, "新表"));
        foreach (var version in (int[])[1, 2])
            asker.Current.Report(asker.Starts.Last().Doors[Session.Ask].Propose(new(1, 1, $"ask-{version}"), Session.Ask,
                JsonSerializer.SerializeToElement(new { text = $"第{version}版行吗？", session = target, materials = new[] { $"{Table}, version {version}" } })));
        await rig.Until(Rig.Written(QuestionSent, id), (await rig.Until(Rig.Written(QuestionSent, id)))[^1].Seq);

        reviewer.Current.End("yielded");
        var first = (await rig.Input(target, 2, reviewer)).Text;
        reviewer.Current.Text("行。");
        reviewer.Current.End("yielded");
        var second = (await rig.Input(target, 3, reviewer)).Text;
        var told = new[] { first, second }.ToDictionary(words => words.Contains("第1版行吗？") ? 1 : 2);
        Assert.Equal(("旧表", "新表"), (await Opened(rig, There, told[1], $"[Material {Table}"), await Opened(rig, There, told[2], $"[Material {Table}")));
        Assert.Equal([2, 3], told.Values.Select(words => Version(words, Table)).Order());
        foreach (var version in (int[])[1, 2])
        {
            var there = Version(told[version], Table);
            Assert.Contains(asker.Results, r => r.Contains($"{Table}, version {version}{(there == version ? "" : $" (version {there} to the one asked)")}, from person."));
        }
    }

    // The question was told version 2 while the person's own file, which has no number in the words, got there first.
    [Fact]
    public async Task A_file_the_person_sends_meanwhile_leaves_a_question_the_version_it_tells()
    {
        const string Here = "/work/here", There = "/work/there", Table = "表.xlsx";
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        var target = await Begin(rig, "reviewer", There, await Give(rig, Table, "对岸的表"));
        var id = await Begin(rig, "builder", Here, await Give(rig, Table, "这边的表"));
        Calls(builder, 1, Session.Ask, new { text = "行吗？", session = target, materials = new[] { Table } });
        await rig.Until(Rig.Written(QuestionSent, id));
        var own = KeptFile.Write([await Give(rig, Table, "补发的表")])!;
        await rig.Window.CallAsync(new Message(Say, target)
            { Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "用这张。", Attrs = Attrs.None.With(FilesAttr, own) }).WaitAsync(Patience.Token);
        reviewer.Current.End("yielded");
        Assert.StartsWith("用这张。", (await rig.Input(target, 2, reviewer)).Text);
        reviewer.Current.End("yielded");
        Assert.Equal(2, Version((await rig.Input(target, 3, reviewer)).Text, Table));
        var kept = KeptFile.Read((await Kept(rig, target, Table + ", version 1", Table + ", version 2", Table + ", version 3")).Body);
        Assert.Equal(["对岸的表", "这边的表", "补发的表"], await Task.WhenAll(kept.Select(f => Text(rig, f))));
    }

    // Each is sent again to the attempt that follows, and none overtakes another on the way, nor does one that had not left yet.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Several_questions_that_waited_when_daoris_closed_are_read_in_the_order_they_were_asked(bool unsent)
    {
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        var target = await rig.Running("review", role: "reviewer");
        var id = await rig.Running();
        string[] asked = ["一？", "二？", "三？", "四？", "五？"];
        foreach (var (i, text) in asked.Index())
        {
            if (i > 0) await rig.SayAndRun(id, "接着问。", i + 1);
            var before = rig.Record()[^1].Seq;
            var held = unsent && i == asked.Length - 1;
            if (held) rig.Store.FailOnce(c => c.Messages.Any(Rig.Written(QuestionSent, id)), new Rig.Recorded.Busy());
            Calls(builder, i + 1, Session.Ask, new { text, session = target });
            if (held) await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
            else await rig.Until(Rig.Written(QuestionSent, id), before);
        }
        await using var again = await rig.Restart();
        await again.Ran(target, 2);
        for (var turn = 3; turn < 3 + asked.Length; turn++)
        {
            reviewer.Current.End("yielded");
            await again.Ran(target, turn);
        }
        Assert.Equal(asked.Select(text => Rig.From(id, text)), reviewer.Turns.Skip(2).Select(t => t.Input.Text));
    }

    // It never read the question, and the person who stopped it may leave it so. The asker hears that instead of waiting.
    [Fact]
    public async Task A_question_still_waiting_when_the_one_asked_is_stopped_is_told_so_once()
    {
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        var target = await rig.Running("review", role: "reviewer");
        var id = await rig.Running();
        Calls(builder, 1, Session.Ask, new { text = "行吗？", session = target });
        var sent = (await rig.Until(Rig.Written(QuestionSent, id)))[^1];
        await rig.Call(Stop, target);
        Assert.Equal($"Answer to {Rig.Body(sent)["question"]}\n{Question.Gone}", (await rig.Input(id, 2, builder)).Text);
        Assert.Single(reviewer.Turns);
        Assert.Single(rig.Record(), m => m.Message.Kind == WorkAsk);
    }

    // The same bare name means the agent's own file at first and the one that came back later. What went is said each time.
    [Fact]
    public async Task What_went_is_named_with_whose_it_is()
    {
        const string Here = "/work/here";
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        await Write(rig, Here, Draft, "第一稿");
        var id = await Begin(rig, "builder", Here);
        async Task<string> Asks(int turn, string name, string? back)
        {
            var before = rig.Record()[^1].Seq;
            Calls(builder, turn, Session.Ask, new { text = "看看。", role = "reviewer", materials = new[] { name } });
            var start = (await rig.Until(m => m.Message.Kind == Requested && Rig.Body(m)["parent"] is not null, before))[^1];
            await rig.Ran(start.Message.Subject, 1);
            if (back is null) reviewer.Current.Text("好。");
            else
            {
                await Write(rig, Here, Draft, back);
                Calls(reviewer, 1, Session.HandBack, new { result = "改好了。", files = new[] { Draft } });
                await rig.Until(Rig.Written(ActOutcome, start.Message.Subject));
            }
            reviewer.Current.End("yielded");
            await rig.Input(id, turn + 1, builder);
            return start.Message.Subject;
        }
        var other = await Asks(1, Draft, "审过的稿");
        Assert.Contains($" with {Draft}, version 1, from your folder. ", builder.Results.Last());
        await Asks(2, Draft, null);
        Assert.Contains($", from session:{other}. ", builder.Results.Last());
        await Asks(3, "./" + Draft, null);
        Assert.Contains(", from your folder. ", builder.Results.Last());
    }
}
