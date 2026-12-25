using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

/// <summary>What a person presses on a task, and what the window sends on for them.</summary>
public sealed class TaskPressTests : HostFixture
{
    [Fact]
    public async Task A_window_continues_the_task_record_across_restart_at_the_original_boundary_and_opens_one_retrospective()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        Assert.Null((await Press(window, row, "note", new { text = "kept" })).Refusal);
        await Press(window, row, "note", new { text = "last" });
        var revision = (await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task?.NoteCount == 2))).Task!.Revision;
        async Task<Views.BoardPage> Page(long version, string? cursor = null, int? limit = 1) =>
            (await Press(window, row, "record", cursor is null
                ? new { repository = "lib", limit } : new { repository = "lib", limit, cursor }, version: version)).History!;
        var first = await Page(revision);
        Assert.Equal("last", Assert.Single(first.Entries).Note!.Text);
        var second = await Page(revision, first.Cursor);
        await Press(window, row, "note", new { text = "later" });
        await Quit();
        window = await Open();
        var restored = window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == row).Task!;
        var bookmark = restored.Bookmark!;
        Assert.True(restored.Revision > revision);
        Assert.Equal((revision, first.Start, second.Start, 1), (bookmark.Revision, bookmark.Previous, bookmark.Start, bookmark.Limit));
        var next = await Page(bookmark.Revision, bookmark.Start, bookmark.Limit);
        Assert.Equivalent(second, next, strict: true);
        Assert.Equal("kept", Assert.Single(next.Entries).Note!.Text);
        var tail = await Page(bookmark.Revision, next.Cursor, bookmark.Limit);
        Assert.Null(Assert.Single(tail.Entries).Note);
        Assert.Null(tail.Cursor);
        Assert.Equivalent(first, await Page(bookmark.Revision, bookmark.Previous, bookmark.Limit), strict: true);
        var current = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task?.Bookmark is { Previous: null } b && b.Start == first.Start));
        Assert.Null((await Press(window, row, "abandon", version: current.Task!.Revision)).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("retrospective")));
        var query = new { repository = "lib", title = "Repair", role = "editor" };
        var opened = await Press(window, row, "retrospective", query, "review");
        Assert.NotNull(opened.TaskId);
        Assert.Equal(opened.TaskId, (await Press(window, row, "retrospective", query, "review")).TaskId);
    }

    [Fact]
    public async Task Only_offered_task_controls_reach_Work_and_a_retry_reads_the_original_ending()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        var task = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("abandon")));
        var version = task.Task!.Revision;
        Assert.NotNull((await Press(window, row, "status", new { status = "abandoned" }, version: version)).Refusal);
        Assert.NotNull((await Press(window, "home", "board", new { repository = "lib" })).Refusal);
        Assert.Equal("tasks.changed", (await Press(window, row, "abandon", version: version - 1)).Refusal?.Words.Key);
        var done = await Press(window, row, "abandon", key: "leave", version: version);
        Assert.Null(done.Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && !r.Acts.Contains("abandon")));
        Assert.Equal(done, await Press(window, row, "abandon", key: "leave", version: version));
        Assert.NotNull((await Press(window, row, "claim")).Refusal);
    }

    [Fact]
    public async Task Two_window_steers_on_the_same_tree_commit_exactly_one_direction_on_every_row()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        // Both parts need another saved task, so neither starts. Keep Wait offered on that task while the
        // request that waits for it remains an invalid target. Work must still reject the cycle.
        var other = (await Press(window, "home", "open", Draft)).TaskId!;
        await Press(window, "home", "open", Draft);
        object[] parts = [new { title = "One", brief = "first", role = "writer", tasks = new[] { other } }, new { title = "Two", brief = "last", role = "reader" }];
        Assert.Null((await Press(window, row, "split", new { children = parts, ordered = true })).Refusal);
        var parent = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Children.Count == 2));
        var cycle = await Press(window, "task/" + other, "wait", new { tasks = new[] { row[5..] } });
        Assert.Equal("tasks.cycle", cycle.Refusal!.Words.Key);
        Task<Views.PressReply> Redirect(string text) =>
            Press(window, row, "redirect", new { subtree = true, text }, text, parent.Task!.Revision);
        var results = await Task.WhenAll(Redirect("first"), Redirect("second"));
        Assert.Equal("tasks.changed", Assert.Single(results, r => r.Refusal != null).Refusal!.Words.Key);
        var won = Assert.Single(results, r => r.Refusal == null);
        static string? Told(Views.Row r) => r.Task?.Notes.SingleOrDefault(n => n.Action?.Key == "views.task.redirect")?.Text;
        var current = await Observe(window, rows => rows.Count(r => Told(r) is not null) == 3 ? rows : null);
        Assert.All(current.Where(r => r.Id == row || parent.Children.Contains(r.Id)), r =>
            Assert.Equal(won == results[0] ? "first" : "second", Told(r)));
    }

    [Theory]
    [InlineData("home", "start")]
    [InlineData("session/8", "send")]
    public void Conversations_deliver_files_with_the_words_even_without_a_task(string row, string verb)
    {
        var payload = JsonSerializer.SerializeToElement(new
        {
            role = "editor", folder = "/work", text = "Check",
            materials = new[] { new { name = "潮.csv", text = "1,中\r\n" }, new { name = "empty", text = "" } },
        });
        var (request, error) = Presses.Request(new(row, 1, verb, payload, "letter"), default);
        Assert.Null(error);
        Assert.Equal("Check\n\n[Material 潮.csv, version 1]\n1,中\r\n\n[End of material 潮.csv]" +
            "\n\n[Material empty, version 1]\n\n[End of material empty]", request!.Body);
    }

    [Fact]
    public void The_window_requests_landing_through_Work_with_only_the_displayed_task_and_revision()
    {
        var press = new Views.PressRequest("task/7", 21, "land", JsonSerializer.SerializeToElement(new { command = "other" }), "op");
        var (request, error) = Presses.Request(press, default);
        Assert.Null(error);
        Assert.Equal((Act("land"), "op", Value.Of("21")), (request!.Kind, request.Key, request.Attrs["tree"]));
        var field = Assert.Single(JsonElement.Parse(request.Body).EnumerateObject());
        Assert.Equal(("task", "7"), (field.Name, field.Value.GetString()));
    }

    [Theory]
    [InlineData("""{"repository":"lib","brief":"b","start":true}""", true)]
    [InlineData("repository=lib brief=b start=true", true)]
    [InlineData("repository=lib brief=b start=false", false)]
    [InlineData("repository=lib brief=b", false)]
    public void A_person_can_start_on_open_from_the_window_or_console(string fields, bool start)
    {
        var payload = ConsoleCommand.Parse("press home open " + fields).Command.Payload;
        var (request, error) = Presses.Request(new("home", 0, "open", payload, "op"), default);
        Assert.Null(error);
        Assert.Equal(start ? Value.Of("true") : null, request!.Attrs["start"]);
        Assert.Equal(["repository", "brief"], JsonElement.Parse(request.Body).EnumerateObject().Select(f => f.Name));
    }

    [Fact]
    public async Task The_draft_previews_Map_matches_for_the_brief_and_workspace_before_opening_a_task()
    {
        foreach (var name in new[] { "app", "lib" })
        {
            var file = home.Path / Scope.Repository(name).File(false);
            await files.CreateFolderAsync(file.Parent!.Value);
            await files.WriteWholeAsync(file, JsonSerializer.SerializeToUtf8Bytes(new
                { version = 1, repositoryFolder = "/work/" + name, mainLine = "next", workspace = "garden" }));
        }
        var window = await Interactive();
        var edge = new { repository = "app", provider = "lib", kind = "schema", key = "words", reason = "Keep {raw}" };
        Task<Views.PressReply> Add() => Press(window, "map/app", "add", edge, "edge");
        var added = await Add();
        Assert.Equal("map.done.add", added.Outcome?.Key);
        var corrected = JsonElement.Parse((await Written(Daoris.Map.MapProtocol.Corrected)).Message.Body);
        Assert.Equal((Person, "desktop"), (corrected.GetProperty("by").GetString(), corrected.GetProperty("seat").GetString()));
        Assert.Equal(added.Sequence, (await Add()).Sequence);
        var row = await Observe(window, rows => rows.FirstOrDefault(r => r.Dependency?.Edge.Surface.Key == edge.key));
        Assert.Equal(edge.reason, Assert.Single(row.Dependency!.History).Reason);
        Task<Views.PressReply> Preview(string workspace) =>
            Press(window, "home", "impact", new { repository = "lib", workspace, text = "Edit words." });
        Assert.Equal(["lib", "app"], (await Preview("garden")).Impact!.Affected);
        Assert.Null((await Preview("other")).Impact);
        Assert.DoesNotContain(window.Open(new("home")).Snapshot!.Rows, r => r.Kind == "task");
    }

    [Fact]
    public void A_resume_waiting_for_its_own_helpers_uses_the_settling_words()
    {
        var reply = Presses.Reply(new("session/s", 2, "resume", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Attrs = Attrs.None.With("settling", "s") }), null, null, null));
        Assert.Equal("views.folderSettling", reply.Refusal?.Words.Key);
        Assert.Equal("s", reply.Refusal!.Words.Args!["session"]);
    }

    [Fact]
    public void A_refused_send_names_the_message_and_keeps_the_runtime_reason()
    {
        var reply = Presses.Reply(new("session/s", 2, "send", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Text = "closed" }), null, null, null));
        Assert.Equal("views.messageRefused", reply.Refusal?.Words.Key);
        Assert.Equal("closed", reply.Refusal?.Text);
        Assert.Equal(9, reply.Sequence);
    }

    [Fact]
    public void A_partial_open_reports_the_invitee_and_still_takes_the_person_to_the_new_chat()
    {
        var reply = Presses.Reply(new("home", 1, "start", null, "op"), new(9, new(10, null, default, new(Started, "s")
        {
            Text = "Wren: folder unavailable",
            Attrs = Attrs.None.With(BringAttr, """[{"companion":"wren","role":"guest"}]"""),
        }), null, null, null));
        Assert.Equal("s", reply.Session);
        Assert.Equal(["companion/wren"], reply.Missed!);
        Assert.Equal(("views.partlySent", "Wren: folder unavailable"), (reply.Refusal?.Words.Key, reply.Refusal?.Text));
    }

    [Fact]
    public void A_send_only_some_of_a_chat_took_names_the_others_as_the_page_sends_to_them()
    {
        var reply = Presses.Reply(new("session/s", 2, "send", null, "op"), new(9, new(10, null, default, new(Refused, "s")
        {
            Text = "Rook: it is stopped; Finch: no such folder",
            Attrs = Attrs.None.With(ToAttr, Value.List("r")).With(BringAttr, """[{"companion":"finch","role":"writer"}]"""),
        }), null, null, null));
        Assert.Equal(("views.partlySent", "Rook: it is stopped; Finch: no such folder", false), (reply.Refusal?.Words.Key, reply.Refusal?.Text, reply.Retryable));
        Assert.Equal(["session/r", "companion/finch"], reply.Missed!);
    }

    [Fact]
    public void A_hand_over_asks_the_runtime_for_its_session_and_a_refusal_says_the_work_stays_where_it_was()
    {
        var (request, error) = Presses.Request(new("session/s", 2, "move", null, "op"), default);
        Assert.Null(error);
        Assert.Equal((Move, "s", "op", ""), (request!.Kind, request.Subject, request.Key, request.Body));
        var done = Presses.Reply(new("session/s", 2, "move", null, "op"),
            new(9, new(10, null, default, new(CarriedOut, "s")), null, null, null));
        Assert.Equal("views.done.move", done.Outcome?.Key);
        var refused = Presses.Reply(new("session/s", 2, "move", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Text = "its role names no other agent",
                Attrs = Attrs.None.With("move", "none") }), null, null, null));
        Assert.Equal(("views.moveNone", null), (refused.Refusal?.Words.Key, refused.Refusal?.Text));
    }

    // The names go to the runtime as they stand. An empty choice is none, so the model goes by its own effort and an account is chosen.
    [Theory]
    [InlineData("{}", "")]
    [InlineData("""{"provider":null,"model":null}""", "")]
    [InlineData("""{"provider":"second","model":" opus ","effort":"low","account":"night"}""", "provider=second model=opus effort=low account=night")]
    [InlineData("""{"provider":"second","model":"opus","effort":"","account":null}""", "provider=second model=opus")]
    [InlineData("""{"provider":"second"}""", "provider=second")]
    [InlineData("""{"provider":"second","effort":"deep"}""", "provider=second effort=deep")]
    [InlineData("""{"model":"opus"}""", null)]
    [InlineData("""{"effort":"low"}""", null)]
    [InlineData("""{"provider":"second","model":7}""", null)]
    [InlineData("""{"provider":"second","model":"opus","account":["night"]}""", null)]
    // Dropped, each of these would let another model than the one meant go on.
    [InlineData("""{"provider":"second","modle":"opus"}""", null)]
    [InlineData("""{"Provider":"second"}""", null)]
    [InlineData("\"second\"", null)]
    public void A_model_the_person_names_goes_along_whole_or_the_press_is_refused(string payload, string? attrs)
    {
        var (request, error) = Presses.Request(new("session/s", 2, "move", System.Text.Json.JsonElement.Parse(payload), "op"), default);
        Assert.Equal(attrs is null ? "views.invalid" : null, error?.Refusal?.Words.Key);
        if (attrs is null) return;
        Assert.Equal((Move, "s", ""), (request!.Kind, request.Subject, request.Body));
        Assert.Equal(attrs, string.Join(' ', new[] { "provider", "model", "effort", "account" }
            .Where(name => request.Attrs[name] is not null).Select(name => $"{name}={((Value.Text)request.Attrs[name]!).V}")));
    }

    [Fact]
    public void A_named_model_that_cannot_go_on_is_told_with_the_runtimes_reason()
    {
        var refused = Presses.Reply(new("session/s", 2, "move", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Text = "second/opus has no driver here" }), null, null, null));
        Assert.Equal(("views.moveRefused", "second/opus has no driver here"), (refused.Refusal?.Words.Key, refused.Refusal?.Text));
    }
}
