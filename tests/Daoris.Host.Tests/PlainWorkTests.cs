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
public sealed class PlainWorkTests : WorkFixture
{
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
    public async Task A_third_driver_without_a_login_reads_when_two_providers_serve_the_writers_family()
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            { "version": 1, "defaults": { "cast": { "provider": "first", "next": [
                { "provider": "second" }, { "provider": "third" } ] } } }
            """u8.ToArray());
        driver = new("first", plain: true, model: "shared") { HandBackText = () => Notice };
        var mirror = new Scripted("second", model: "shared");
        var third = new Scripted("third", model: "other") { HandBackText = () => Pass };
        host = WithDriver(FakeClock.Lease, mirror, third);
        var window = await Open();
        var opened = await Press(window, "home", "open", new { brief = Words });
        Assert.Null(opened.Refusal);
        var result = (await Shown(window, "task/" + opened.TaskId, t => t.Outcome?.Key == "views.record.done")).Task!.Result!;
        Assert.Equal(("third", "other", false), (result.Reader!.Provider, result.Reader.Model, result.Reader.Fallback));
        Assert.Empty(mirror.Starts);
        Assert.Contains(Notice, Said(third));
        Assert.True(Assert.Single(third.Starts).ReadOnly);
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
        // Done offers one thing to change: the request itself. A repository's checks are not offered. Looking back on it is (note 209).
        // A verdict precedes the room's return. The completed task carries the revision for the next press.
        Task<Views.Row> Delivered(int changes) => Observe(window, rows => rows.SingleOrDefault(r =>
            r.Id == row && r.State?.Key == "views.task.done" && r.Task?.Outcome?.Key == "views.record.done" && r.Task.Result?.Changes == changes));
        var returned = await Delivered(0);
        Assert.Equal(["redirect"], returned.Task!.Steering.Select(s => s.Action));
        Assert.Contains("retrospective", returned.Acts);

        // The person changes it after it came back: the same request is written and read again in a new room.
        const string Later = "再晚半小时，其他不变。";
        const string Again = "周六下午三点，欢迎来三楼阅览室参加读书会。请带一本读过的书，或带一份手写摘录来分享。";
        alpha.HandBackText = () => Again;
        Assert.Null((await Press(window, row, "redirect", new { text = Later }, version: returned.Task.Revision)).Refusal);
        var redone = await Delivered(1);
        Assert.Equal((Again, "views.review.pass"), (redone.Task!.Result!.Text, redone.Task.Result.Verdict?.Key));
        Assert.Contains(Later, alpha.Turns.Last().Input.Text);
        Assert.Contains(Words, alpha.Turns.Last().Input.Text);
        Assert.Contains(Later, beta.Turns.Last().Input.Text);

        // The history keeps each version handed back and the verdict on it.
        var read = await Press(window, row, "record", new { limit = 64 }, version: redone.Task.Revision);
        Assert.True(read.Refusal is null, read.Refusal?.Words.Key + " " + read.Refusal?.Text);
        var judged = read.History!.Entries.Where(e => e.Result?.Verdict is not null).Select(e => (e.Result!.Text, e.Result.Changes,
            e.Result.Verdict!.Key, e.Result.Reader!.Provider)).ToArray();
        Assert.Equal([(Again, 1, "views.review.pass", "beta"), (Notice, 0, "views.review.pass", "beta")], judged);
    }

    [Fact]
    public async Task The_team_works_in_the_folder_the_person_names_and_a_conversation_that_names_none_gets_an_empty_one()
    {
        var kept = FilePath.Parse("/work/club/list.md");
        await files.CreateFolderAsync(kept.Parent!.Value);
        await files.WriteWholeAsync(kept, "three names"u8.ToArray());
        var window = await TwoMakers();
        Assert.Equal("views.badFolder", (await Press(window, "home", "folder", new { path = "/work/none" })).Refusal?.Words.Key);
        var folder = (await Press(window, "home", "folder", new { path = "/work/club" })).Folder;
        Assert.Equal("/work/club", folder);

        var opened = await Press(window, "home", "open", new { brief = Words, folder });
        Assert.Null(opened.Refusal);
        var done = await Shown(window, "task/" + opened.TaskId, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal(("", folder, folder), (done.Task!.Repository, done.Task.Folder, done.Groups?.Repository));
        Assert.Equal(folder, Assert.Single(alpha.Starts).Folder);
        Assert.NotEqual(folder, Assert.Single(beta.Starts).Folder);
        // Only the room that held the lease goes back.
        await Written("copies.removed@1");
        Assert.NotNull(await files.StatAsync(kept));

        var talk = await Press(window, "home", "start", new { role = "writer", folder = "", text = Change });
        Assert.Null(talk.Refusal);
        var row = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + talk.Session));
        var own = row.Evidence.Request!.Folder;
        Assert.EndsWith("/conversations/" + talk.Session, own);
        Assert.Equal(EntryKind.Folder, (await files.StatAsync(FilePath.Parse(own)))?.Kind);
        Assert.Null(row.Groups?.Repository);
        // A project named without its folder is not quietly left out.
        Assert.Equal("views.needFolder", (await Press(window, "home", "start", new { role = "writer", repository = "lib", text = Change })).Refusal?.Words.Key);

        // An agent asked from Settings goes by the project and leaves its folder alone.
        var asked = await Press(window, "settings", "start", new { role = "writer", repository = "lib", text = Change });
        Assert.Null(asked.Refusal);
        row = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + asked.Session));
        Assert.EndsWith("/conversations/" + asked.Session, row.Evidence.Request!.Folder);
        Assert.Equal("lib", row.Evidence.Request.Place.Repository);
    }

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

        // The person changes their mind while another maker reads the old draft. It stays to be read, as one the request has moved past, for as long as
        // the next is written, and whoever read it was let go and did not fail.
        var writing = new TaskCompletionSource();
        alpha.BeforeTurn = writing.Task;
        Assert.Null((await Press(window, row, "redirect", new { text = Change }, version: checking.Task!.Revision)).Refusal);
        await Until(window, () => beta.Turns.First().Token.IsCancellationRequested);
        await Until(window, () => alpha.Turns.Count == 2);
        var moved = (await Shown(window, row, t => t.Holder is not null)).Task!.Result!;
        Assert.Equal((Old, 1, false, "views.result.changed"), (moved.Text, moved.Number, moved.Reading, moved.Overtaken?.Key));
        var read = "session/" + beta.Starts.First().Session;
        Views.Row Reading() => window.Open(new(row)).Snapshot!.Rows.Single(r => r.Step?.Target == read);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == read && r.Signal != Views.Signal.Live));
        Assert.Equal(("views.story.overtaken", Views.Signal.Rest), (Reading().Words.Key, Reading().Signal));
        writing.SetResult();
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
        Assert.Equal((2, null), (done.Task.Result.Number, done.Task.Result.Overtaken?.Key));
        Assert.Equal("views.story.overtaken", Reading().Words.Key);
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
        var window = await TwoMakers(writerStall: writing.Task);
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
    public async Task Quitting_while_the_writer_works_lets_it_finish_after_reopening_and_the_reader_never_gets_the_writer_s_instructions()
    {
        const string Private = "Keep your working notes in notes.md and judge your own draft before handing back.";
        var writing = new TaskCompletionSource();
        var window = await TwoMakers(writerStall: writing.Task, machine: $$"""
            { "version": 1,
              "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] } },
              "roles": { "writer": { "instructions": "{{Private}}" } } }
            """);
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Until(window, () => alpha.Turns.Count == 1);
        await Quit();
        window = await Open();
        writing.SetResult();
        var done = await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal((Notice, "beta"), (done.Task!.Result!.Text, done.Task.Result.Reader!.Provider));
        Assert.Equal(2, alpha.Starts.Count);
        Assert.Single(alpha.Starts.Select(s => s.Session).Distinct());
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
        driver = new("alpha", handsBack: false, model: "alpha-model") { Tools = [("hand_over", new { text = Note })] };
        beta = new("beta", writing.Task, model: "beta-model");
        host = WithDriver(FakeClock.Lease, beta);
        var window = await Open();
        var opened = await Press(window, "home", "open", new { brief = "Write a birdwatching invitation with a meeting phrase." });
        Assert.Null(opened.Refusal);
        await Until(window, () => beta.Turns.Count == 1);
        Assert.Contains(Note, beta.Turns.Single().Input.Text);
        await Quit();

        window = await Open();
        await Until(window, () => alpha.Turns.Count > 1 || beta.Turns.Count > 1);
        Assert.Single(alpha.Turns);
        Assert.Equal(beta.Starts.First().Session, beta.Starts.Last().Session);
        Assert.Contains(beta.Starts.Last().Window, e => e.Text.Contains(Note));
        Assert.Equal(beta.Starts.First().Folder, beta.Starts.Last().Folder);
        Assert.DoesNotContain(Session.HandOver, beta.Starts.Last().Doors.Keys);

        // The role changes before another restart. It decides who takes new work. What the second agent has under way stays with it.
        await Quit();
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes("""
            { "version": 1, "defaults": { "cast": { "provider": "alpha" } } }
            """));
        window = await Open();
        await Until(window, () => alpha.Turns.Count > 1 || beta.Turns.Count > 2);
        Assert.Single(alpha.Turns);
        Assert.Equal(beta.Starts.First().Session, beta.Starts.Last().Session);
        Assert.Contains(beta.Starts.Last().Window, e => e.Text.Contains(Note));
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
}
