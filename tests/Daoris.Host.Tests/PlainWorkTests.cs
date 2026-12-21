using System.Text;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;

namespace Daoris.Host.Tests;

// One request in the person's words, through the Host's own window, Copies, Runtime and Work: no repository, role or title.
// Two scripted makers stand in for the agents; everything between them is the product.
public sealed partial class LifetimeTests
{
    const string Words = "帮我把这三条活动记录整理成一份周末读书会的通知。只给我看草稿。\n\n材料：\n1. 周六下午两点，一楼小厅。\n2. 搬到三楼阅览室。\n3. 请带一本读过的书，或带一份手写摘录来分享。";
    const string Change = "推迟半小时。改成两句话的群公告，别把内部记录写进去，也别发出去。";
    const string Notice = "周六下午两点半，欢迎来三楼阅览室参加读书会。请带一本读过的书，或带一份手写摘录来分享。";
    const string Pass = """{"verdict":"pass","findings":"时间、地点与改口一致，没有内部记录。"}""";

    Scripted alpha = null!, beta = null!;

    // The writer's maker is alpha; the person's settings name beta as the next cast, so a reader avoiding alpha gets beta.
    async Task<HostWindow> TwoMakers(Task? readerStall = null, string? machine = null, bool handsBack = true)
    {
        var settings = home.Path / Scope.Machine.File(grants: false);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes(machine ?? """
            { "version": 1,
              "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] } } }
            """));
        alpha = new("alpha", handsBack: handsBack, restrictable: true, model: "alpha-model") { HandBackText = () => Notice };
        beta = new("beta", readerStall, restrictable: true, model: "beta-model") { HandBackText = () => Pass };
        host = new(home, files, programs, load, [alpha, beta], policy, new(FakeClock.Lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry)
            { Handed = new(new Dictionary<string, string> { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" }), OpenStore = path => new Record(this, path) };
        return await Open();
    }

    static string Said(Scripted driver) => string.Join("\n", driver.Turns.Select(t => t.Input.Text));

    [Fact]
    public async Task The_site_assignment_opens_on_the_editors_registered_line_and_keeps_the_original_request()
    {
        var site = home.Path / Scope.Repository("lib").File(grants: false);
        await files.WriteWholeAsync(site, Encoding.UTF8.GetBytes("""
            { "version": 1, "repositoryFolder": "/work", "workspace": "web", "mainLine": "main",
              "roles": { "editor": { "description": "Publish the page", "cast": { "provider": "beta" } } } }
            """));
        var window = await TwoMakers(new TaskCompletionSource().Task, """
            { "version": 1,
              "defaults": { "cast": { "provider": "alpha" } },
              "doors": { "split": { "kind": "act.split@1", "is": "tool", "input": { "type": "object" } } },
              "roles": { "writer": { "doors": { "split": "allow" }, "delegates": [ { "role": "editor", "repository": "lib" } ] } } }
            """);
        alpha.Tools = [("split", new { children = new[] { new { title = "Route", brief = "Move to the hall", role = "editor", repository = "lib" } } })];
        var lead = await Press(window, "home", "open", new { workspace = "club", brief = "Change the meeting place on the site." });
        Assert.Null(lead.Refusal);
        var row = await Observe(window, rows => rows.SingleOrDefault(r => r.Task?.Role == "editor"));
        Assert.Equal(("web", "lib", "main", "task/" + lead.TaskId),
            (row.Task!.Workspace, row.Task.Repository, row.Task.Branch, row.Task.Answers));
        Assert.Equal("Move to the hall", row.Task.Brief);
    }

    [Fact]
    public async Task One_approval_lets_a_colleague_correct_guidance_and_the_reader_receives_the_edit()
    {
        const string before = "Sign 苇间.", after = "Sign 松枝.";
        var window = await TwoMakers(machine: """
            { "version": 1, "doors": { "learn": { "kind": "act.learn@1", "is": "tool", "input": { "type": "object" } } },
              "roles": { "writer": { "doors": { "learn": "ask" } } },
              "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] }, "doors": { "learn": false } } }
            """);
        var source = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Shown(window, source, t => t.Outcome?.Key == "views.record.done");
        Assert.Null((await Press(window, source, "learn", new { audience = "project", text = before, why = "Original" })).Refusal);
        var original = Assert.Single((await Shown(window, source, t => t.Lessons.Count > 0)).Task!.Lessons);
        alpha.Tools = [("learn", new { replaces = original.Id, audience = "project", text = after, why = "Renamed" })];
        var work = "task/" + (await Press(window, "home", "open", new { brief = "New name. " + after })).TaskId;
        var ask = await window.Asks.ReadAsync(bound.Token);
        var card = Views.Permission.Live(ask);
        Assert.Contains("learn", card.Doors);
        Assert.Null((await Press(window, $"ask/{card.Seq}", "answer", new { answer = "once" }, version: ask.Version)).Refusal);
        var task = (await Shown(window, work, t => t.Outcome?.Key == "views.record.done")).Task!;
        var change = Assert.Single(task.Lessons, l => l.Replaces == original.Id);
        Assert.Equal((after, work, task.Result!.Writer), (change.Text, change.Source, change.Author.Args!["name"]));
        Assert.Equal(["session/" + task.Result.Reader!.Session], change.Sessions);
        Assert.Equal(["session/" + task.Result.Writer], task.Lessons.Single(l => l.Id == original.Id).Sessions);
    }

    [Fact]
    public async Task Later_work_recalls_the_projects_words_but_only_the_writer_gets_its_practice()
    {
        const string Rule = "Use the signature 风过白桦.";
        const string Method = "Count lines backwards.";
        var window = await TwoMakers();
        async Task<string> Finish(string workspace)
        {
            var opened = await Press(window, "home", "open", new { workspace, brief = Words });
            Assert.Null(opened.Refusal);
            var row = "task/" + opened.TaskId;
            await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
            return row;
        }
        var source = await Finish("lake");
        Assert.Null((await Press(window, source, "learn", new { audience = "project", text = Rule, why = "House style" })).Refusal);
        Assert.Null((await Press(window, source, "learn", new { audience = "role", text = Method, why = "A missed line" })).Refusal);

        await Quit();
        clock.Now = clock.Now.AddMonths(7);
        window = await Open();
        await Finish("lake");
        static string Seed(Scripted driver) => (driver.Starts.Last().Plain ?? "") + string.Join("\n", driver.Starts.Last().Window.Select(x => x.Text));
        Assert.Contains(Rule, Seed(alpha));
        Assert.Contains(Method, Seed(alpha));
        Assert.Contains(Rule, Seed(beta));
        Assert.DoesNotContain(Method, Seed(beta) + Said(beta));
        Assert.DoesNotContain(Rule, Said(alpha));
        await Finish("reed");
        Assert.DoesNotContain(Rule, Seed(alpha) + Seed(beta));
        Assert.DoesNotContain(Method, Seed(alpha) + Seed(beta));
    }

    [Fact]
    public async Task Plain_words_from_the_window_reach_a_writer_and_a_reader_of_another_maker_and_the_checked_result_comes_back()
    {
        var window = await TwoMakers();
        // The writer reports progress on its own work, which has no repository.
        alpha.Tools = [("status", new { status = "working" })];
        var opened = await Press(window, "home", "open", new { brief = Words });
        Assert.True(opened.Refusal is null, opened.Refusal?.Text);
        var row = "task/" + opened.TaskId;
        var done = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task?.Outcome?.Key == "views.record.done"));
        var task = done.Task!;
        Assert.Equal(Words, task.Brief);
        Assert.Equal("", task.Repository);
        var result = task.Result!;
        Assert.Equal((Notice, "views.review.pass", 0), (result.Text, result.Verdict?.Key, result.Changes));
        // Bare ids: the window adds "session/" when it links them.
        Assert.False(result.Writer.StartsWith("session/") || result.Reader!.Session.StartsWith("session/"));
        Assert.Equal(("beta", "beta-model", false), (result.Reader!.Provider, result.Reader.Model, result.Reader.Fallback));

        Assert.Null(alpha.Refusal);
        var writer = Assert.Single(alpha.Starts);
        var reader = Assert.Single(beta.Starts);
        Assert.Contains(Words, Said(alpha));
        Assert.DoesNotContain("commit", Said(alpha), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("commit", string.Join("\n", writer.Doors.Values.Select(d => d.Description)), StringComparison.OrdinalIgnoreCase);
        Assert.True(reader.ReadOnly);
        Assert.Contains(Notice, Said(beta));
        Assert.Contains(Words, Said(beta));
        // Its history reads from the window without a repository: the words, the draft handed to the reader, the verdict.
        // The room was given back: nothing is left under the managed copies.
        await Written("copies.removed@1");
        // Done offers one thing to change: the request itself. A repository's checks and retrospective are not offered.
        var returned = await Shown(window, row, t => t.Outcome?.Key == "views.record.done" && t.Steering.Any());
        Assert.Equal(["redirect"], returned.Task!.Steering.Select(s => s.Action));
        Assert.DoesNotContain("retrospective", returned.Acts);

        // The person changes it after it came back: the same request is written and read again in a new room.
        const string Later = "再晚半小时，其他不变。";
        const string Again = "周六下午三点，欢迎来三楼阅览室参加读书会。请带一本读过的书，或带一份手写摘录来分享。";
        alpha.HandBackText = () => Again;
        Assert.Null((await Press(window, row, "redirect", new { text = Later }, version: returned.Task.Revision)).Refusal);
        var redone = await Shown(window, row, t => t.Outcome?.Key == "views.record.done" && t.Result is { Changes: 1 });
        Assert.Equal((Again, "views.review.pass"), (redone.Task!.Result!.Text, redone.Task.Result.Verdict?.Key));
        Assert.Contains(Later, alpha.Turns.Last().Input.Text);
        Assert.Contains(Words, alpha.Turns.Last().Input.Text);
        Assert.Contains(Later, beta.Turns.Last().Input.Text);

        // The history keeps each version handed back and the verdict on it.
        var read = await Press(window, row, "record", new { limit = 64 }, version: redone.Task.Revision);
        Assert.True(read.Refusal is null, read.Refusal?.Words.Key + " " + read.Refusal?.Text);
        var judged = read.History!.Entries.Where(e => e.Result?.Verdict is not null).Select(e => (e.Result!.Text, e.Result.Changes,
            e.Result.Verdict!.Key, e.Result.Reader!.Provider)).ToArray();
        Assert.Equal([(Notice, 0, "views.review.pass", "beta"), (Again, 1, "views.review.pass", "beta")], judged);
    }

    Task<Views.Row> Shown(HostWindow window, string row, Func<Views.BoardTask, bool> seen) =>
        Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task is { } t && seen(t)));

    [Fact]
    public async Task A_change_while_the_old_draft_is_read_restarts_the_writer_and_survives_quitting_twice_without_repeating_work()
    {
        const string Old = "周六下午两点，三楼阅览室。";
        var reading = new TaskCompletionSource();
        var window = await TwoMakers(reading.Task);
        alpha.HandBackText = () => alpha.Turns.Count > 1 ? Notice : Old;
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        var checking = await Shown(window, row, t => t.Result is { Text: Old, Reader: null });
        await Until(window, () => beta.Turns.Count == 1);

        // The person changes their mind while another maker reads the old draft.
        Assert.Null((await Press(window, row, "redirect", new { text = Change }, version: checking.Task!.Revision)).Refusal);
        await Until(window, () => beta.Turns.First().Token.IsCancellationRequested);
        await Until(window, () => alpha.Turns.Count == 2);
        Assert.Contains(Change, alpha.Turns.Last().Input.Text);
        Assert.Contains(Words, alpha.Turns.Last().Input.Text);
        await Shown(window, row, t => t.Result is { Text: Notice, Changes: 1 });
        await Until(window, () => beta.Turns.Count == 2);
        Assert.Contains(Change, beta.Turns.Last().Input.Text);
        Assert.DoesNotContain(Old, beta.Turns.Last().Input.Text);

        // Quit while the new draft is being read; the reading continues after reopening, once.
        await Quit();
        window = await Open();
        reading.SetResult();
        var done = await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal((Notice, 1, "views.review.pass"), (done.Task!.Result!.Text, done.Task.Result.Changes, done.Task.Result.Verdict?.Key));
        Assert.Equal("beta", done.Task.Result.Reader!.Provider);
        Assert.Contains(done.Task.Notes, n => n.Text.Contains("replacement reader"));
        var (writers, readers) = (alpha.Starts.Count, beta.Starts.Count);
        await Quit();
        window = await Open();
        await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal((writers, readers), (alpha.Starts.Count, beta.Starts.Count));
    }

    [Fact]
    public async Task Stop_while_writing_stays_stopped_gives_the_room_back_and_starts_nothing_after_reopening()
    {
        var writing = new TaskCompletionSource();
        var window = await TwoMakers();
        alpha = new("alpha", writing.Task, restrictable: true, model: "alpha-model") { HandBackText = () => Notice };
        host = new(home, files, programs, load, [alpha, beta], policy, new(FakeClock.Lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry)
            { Handed = new(new Dictionary<string, string> { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" }), OpenStore = path => new Record(this, path) };
        await Quit();
        window = await Open();
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Until(window, () => alpha.Turns.Count == 1);
        var working = await Shown(window, row, t => t.Holder is not null);
        Assert.True((await Press(window, row, "stop", version: working.Task!.Revision)).Refusal is null);
        await Shown(window, row, t => t.Outcome?.Key == "views.record.stopped");
        await Written("copies.removed@1");
        writing.SetResult();
        await Quit();
        window = await Open();
        var stopped = await Shown(window, row, t => t.Outcome?.Key == "views.record.stopped");
        Assert.Null(stopped.Task!.Result);
        Assert.Equal((1, 0), (alpha.Starts.Count, beta.Starts.Count));
    }

    [Fact]
    public async Task Quitting_while_the_writer_works_starts_it_again_after_reopening_and_the_reader_never_gets_the_writer_s_instructions()
    {
        const string Private = "Keep your working notes in notes.md and judge your own draft before handing back.";
        var writing = new TaskCompletionSource();
        await TwoMakers();
        await Quit();
        var settings = home.Path / Scope.Machine.File(grants: false);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes($$"""
            { "version": 1,
              "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] } },
              "roles": { "writer": { "instructions": "{{Private}}" } } }
            """));
        alpha = new("alpha", writing.Task, restrictable: true, model: "alpha-model") { HandBackText = () => Notice };
        host = new(home, files, programs, load, [alpha, beta], policy, new(FakeClock.Lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry)
            { Handed = new(new Dictionary<string, string> { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" }), OpenStore = path => new Record(this, path) };
        var window = await Open();
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Until(window, () => alpha.Turns.Count == 1);
        await Quit();
        window = await Open();
        writing.SetResult();
        var done = await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal((Notice, "beta"), (done.Task!.Result!.Text, done.Task.Result.Reader!.Provider));
        Assert.Equal(2, alpha.Starts.Count);
        Assert.Contains(alpha.Starts, s => s.Plain?.Contains(Private) == true || s.Window.Any(e => e.Text.Contains(Private)));
        var reader = Assert.Single(beta.Starts);
        Assert.DoesNotContain(Private, (reader.Plain ?? "") + string.Join("\n", reader.Window.Select(e => e.Text)) + Said(beta));
        // Nor the writer's room: the reader reads in a room of its own, so notes the writer kept there are out of its reach.
        Assert.All(alpha.Starts, w => Assert.NotEqual(w.Folder, reader.Folder));
    }

    [Fact]
    public async Task Reopening_mid_handover_keeps_the_recipient_and_the_note_without_repeating_the_first_agents_work()
    {
        const string Note = "Use the meeting phrase 海棠雀鸣. The leader is already confirmed.";
        var settings = home.Path / Scope.Machine.File(grants: false);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes("""
            { "version": 1,
              "doors": { "hand_over": { "kind": "act.hand_over@1", "is": "tool" } },
              "roles": { "writer": { "doors": { "hand_over": "allow" } } },
              "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" }, { "provider": "alpha" } ] } } }
            """));
        var writing = new TaskCompletionSource();
        alpha = new("alpha", handsBack: false, model: "alpha-model") { Tools = [("hand_over", new { text = Note })] };
        beta = new("beta", writing.Task, model: "beta-model");
        host = new(home, files, programs, load, [alpha, beta], policy, new(FakeClock.Lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry)
            { Handed = new(new Dictionary<string, string> { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" }), OpenStore = path => new Record(this, path) };
        var window = await Open();
        var opened = await Press(window, "home", "open", new { brief = "Write a birdwatching invitation with a meeting phrase." });
        Assert.Null(opened.Refusal);
        await Until(window, () => beta.Turns.Count == 1);
        Assert.Contains(Note, beta.Turns.Single().Input.Text);
        await Quit();

        window = await Open();
        await Until(window, () => alpha.Turns.Count > 1 || beta.Turns.Count > 1);
        Assert.Single(alpha.Turns);
        Assert.Contains(Note, beta.Turns.Last().Input.Text);
        Assert.Equal(beta.Starts.First().Folder, beta.Starts.Last().Folder);
        Assert.DoesNotContain(Session.HandOver, beta.Starts.Last().Doors.Keys);

        // The role changes before another restart. Only the current role can select a model.
        await Quit();
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes("""
            { "version": 1, "defaults": { "cast": { "provider": "alpha" } } }
            """));
        alpha.Tools = [];
        alpha.BeforeTurn = writing.Task;
        window = await Open();
        await Until(window, () => alpha.Turns.Count > 1 || beta.Turns.Count > 2);
        Assert.Equal(2, alpha.Turns.Count);
        Assert.Contains(Note, alpha.Turns.Last().Input.Text);
    }

    // A writer that stopped to ask the person for something only they can give holds no run when Daoris quits. Its task keeps the
    // room and the claim, so after reopening the same session still waits with its question, and one answer in it finishes the work.
    [Fact]
    public async Task A_writer_asking_the_person_still_waits_after_reopening_and_one_answer_in_its_session_finishes_the_work()
    {
        const string Signature = "枝头听雨";
        const string Card = "感谢一年的陪伴。—— 枝头听雨";
        var window = await TwoMakers(handsBack: false);
        var row = "task/" + (await Press(window, "home", "open", new { brief = "写一张志愿者感谢卡，落款用我的四字署名。" })).TaskId;
        var writer = (await Shown(window, row, t => t.Holder is not null)).Task!.Holder!;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == writer && r.Section == Views.SessionSection.NeedsYou));
        await Quit();

        window = await Open();
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == writer && r.Section == Views.SessionSection.NeedsYou));
        Assert.Equal(writer, (await Shown(window, row, t => t.Holder is not null)).Task!.Holder);
        Assert.Single(alpha.Turns);
        alpha.Tools = [(Session.HandBack, new { result = Card })];
        Assert.Null((await Press(window, writer, "send", new { text = Signature }, "signature")).Refusal);
        var done = await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal((Card, "views.review.pass"), (done.Task!.Result!.Text, done.Task.Result.Verdict?.Key));
        Assert.Equal(writer, "session/" + done.Task.Result.Writer);
        // The question is asked once: the same writer heard the answer in its own conversation, in the same room.
        Assert.Equal(2, alpha.Turns.Count);
        Assert.Contains(Signature, alpha.Turns.Last().Input.Text);
        Assert.Single(alpha.Starts.Select(s => s.Folder).Distinct());
        // The reader reads the person's answer with the request.
        Assert.Contains($"[{Runtime.Protocol.RuntimeProtocol.Person}]\n{Signature}", Said(beta));
    }

    // Each driver step is followed by a fact the window shows, so a predicate on the drivers is read at each change.
    Task Until(HostWindow window, Func<bool> seen) => Observe(window, rows => seen() ? rows : null);
}
