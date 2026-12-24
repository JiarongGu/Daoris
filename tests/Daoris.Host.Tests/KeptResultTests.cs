using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Host.Tests;

// What becomes of work without a repository once it is handed back: its files, the draft nobody approved, and the version the person takes.
public sealed class KeptResultTests : WorkFixture
{
    const string Findings = "表里少了集合时间。";
    static readonly string Fix = $$"""{"verdict":"fix","findings":"{{Findings}}"}""";

    [Fact]
    public async Task Kept_result_a_named_file_outlives_the_room_and_the_person_takes_the_version_its_reader_criticised()
    {
        const string Sheet = "时间,地点\n14:30,三楼阅览室\n", Name = "成果/安排.csv";
        var writing = new TaskCompletionSource();
        var window = await TwoMakers(writerStall: writing.Task, handsBack: false, machine: """
            { "version": 1, "defaults": { "reviseOnce": false,
              "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] } } }
            """);
        var (told, opened) = ("", (byte[]?)null);
        beta.HandBackText = () =>
        {
            // The reader is told where the file is, and it opens there from the reader's own folder.
            told = Said(beta).Split('\n').Single(l => l.StartsWith($"- {Name}: ", StringComparison.Ordinal))[$"- {Name}: ".Length..];
            opened = Held(beta, told);
            return Fix;
        };
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Until(window, () => alpha.Turns.Count == 1);
        var room = FilePath.Parse(alpha.Starts.Single().Folder);
        await files.CreateFolderAsync(room / "成果");
        await files.WriteWholeAsync(room / Name, Encoding.UTF8.GetBytes(Sheet));
        await files.WriteWholeAsync(room / "随手记.txt", "working notes"u8.ToArray());
        // A name that is not there is refused while the writer can still correct it. A folder stands for what it holds.
        alpha.Tools = [(Session.HandBack, new { result = Notice, files = new[] { "成果/没有.csv" } }),
            (Session.HandBack, new { result = Notice, files = new[] { "成果" } })];
        writing.SetResult();

        var waiting = await Shown(window, row, t => t.Outcome?.Key == "views.record.person");
        Assert.Contains("成果/没有.csv", alpha.Refusal);
        var result = waiting.Task!.Result!;
        Assert.Equal((Notice, "views.review.fix"), (result.Text, result.Verdict?.Key));
        Assert.Equal([new Views.BoardFile(Name, Encoding.UTF8.GetByteCount(Sheet))], result.Files!);
        Assert.Equal(Sheet, Encoding.UTF8.GetString(opened!));

        Assert.Equal("tasks.changed", (await Press(window, row, "accept", version: waiting.Task.Revision - 1)).Refusal?.Words.Key);
        var (_, taken) = await Decide(window, row, "accept", "person");
        Assert.Equal((null, "tasks.done.accept"), (taken.Refusal?.Words.Key, taken.Outcome?.Key));
        var done = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "views.task.done"));
        // It is the person's word. What the reader found is left as it was, and nobody was asked to write again.
        Assert.Equal(("views.record.accepted", "views.review.fix", Findings), (done.Task!.Outcome?.Key, done.Task.Result!.Verdict?.Key, done.Task.Result.Findings));
        Assert.DoesNotContain("accept", done.Acts);
        Assert.Equal((1, 1), (alpha.Starts.Count, beta.Starts.Count));

        // Copies records a room's removal once its files are deleted, the folder they were moved to included. The file still opens from the task.
        while (FilePath.Parse(JsonElement.Parse((await Written("copies.removed@1")).Message.Body).GetProperty("copy").GetProperty("path").GetString()!) != room) { }
        Assert.Null(await files.StatAsync(room));
        Assert.Null(await files.StatAsync(FilePath.Parse(room.Text + ".trash")));
        var saved = await Press(window, row, "inspect", new { mode = "save", path = Name });
        Assert.Equal(Sheet, Encoding.UTF8.GetString(Convert.FromBase64String(saved.Page!.Data!.Split(',')[1])));

        // The next change goes on from the version the person took, with its file.
        beta.HandBackText = () => Pass;
        alpha.Tools = [(Session.HandBack, new { result = "改好了。" })];
        Assert.Null((await Decide(window, row, "redirect", "done", new { text = Change })).Reply.Refusal);
        await Shown(window, row, t => t.Outcome?.Key == "views.record.done" && t.Result is { Changes: 1, Files: null });
        Assert.Contains(Notice, alpha.Turns.Last().Input.Text);
        Assert.Contains(told, alpha.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task Kept_result_a_draft_sent_back_goes_whole_to_the_next_writer_and_stays_after_that_writer_is_stopped()
    {
        const string First = "周六下午两点半，一楼小厅，欢迎参加读书会。";
        var window = await TwoMakers();
        const string Second = "周六下午两点半，一楼小厅，欢迎来读书。";
        alpha.HandBackText = () => alpha.Turns.Count == 1 ? First : Second;
        beta.HandBackText = () => Fix;
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        var asked = await Shown(window, row, t => t.Outcome?.Key == "views.record.person");
        // The starter gives the first reading to its writer and the second to the person.
        Assert.Equal((2, 2), (alpha.Starts.Count, beta.Starts.Count));
        Assert.Contains(First, alpha.Turns.Last().Input.Text);
        Assert.Contains(Findings, alpha.Turns.Last().Input.Text);
        Assert.Equal(Second, asked.Task!.Result!.Text);

        alpha.BeforeTurn = new TaskCompletionSource().Task;
        Assert.Null((await Decide(window, row, "redirect", "person", new { text = Change })).Reply.Refusal);
        await Until(window, () => alpha.Turns.Count == 3);
        var again = alpha.Turns.Last().Input.Text;
        Assert.Contains(Second, again);
        Assert.Contains(Findings, again);
        Assert.Contains(Change, again);
        var (working, stopping) = await Decide(window, row, "stop", "working");
        Assert.Null(stopping.Refusal);
        Assert.Equal(Second, working.Task!.Result?.Text);
        Assert.DoesNotContain("accept", working.Acts);

        Assert.Null((await Decide(window, row, "accept", "ready")).Reply.Refusal);
        var done = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "views.task.done"));
        Assert.Equal((Second, "views.record.accepted"), (done.Task!.Result!.Text, done.Task.Outcome?.Key));
        Assert.Equal((3, 2), (alpha.Starts.Count, beta.Starts.Count));
    }

    [Fact]
    public async Task Kept_result_taking_a_version_while_it_is_read_ends_the_reading()
    {
        var window = await TwoMakers(new TaskCompletionSource().Task);
        var row = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Shown(window, row, t => t.Result is { Text: Notice, Reading: true });
        await Until(window, () => beta.Turns.Count == 1);
        Assert.Null((await Decide(window, row, "accept", "checking")).Reply.Refusal);
        var done = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "views.task.done"));
        Assert.Equal((Notice, null, "views.record.accepted"), (done.Task!.Result!.Text, done.Task.Result.Verdict?.Key, done.Task.Outcome?.Key));
        await Until(window, () => beta.Turns.First().Token.IsCancellationRequested);
        Assert.Equal((1, 1), (alpha.Starts.Count, beta.Starts.Count));
    }
}
