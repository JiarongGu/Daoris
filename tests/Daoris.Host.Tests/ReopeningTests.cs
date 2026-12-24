using System.Collections.Concurrent;
using System.Text;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Daoris.Work;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Daoris closes and opens again while an agent is at work on a task (note 204). It goes on in its own conversation, with what it had read, what it
/// was told, the model the person picked and whatever it still waits for.</summary>
public sealed class ReopeningTests : WorkFixture
{
    readonly ConcurrentQueue<Message> record = new();

    async Task<HostWindow> Team(string roles)
    {
        committed = record.Enqueue;
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes($$"""
            { "version": 1, "defaults": { "cast": { "provider": "alpha" } }, "roles": { {{roles}} } }
            """));
        return await Open();
    }

    Message[] Written(string kind, string? session = null) => [.. record.Where(m => m.Kind == kind && (session is null || m.Subject == session))];

    [Fact]
    public async Task A_writer_at_work_goes_on_in_its_own_conversation_with_the_files_and_the_effort_it_was_given_however_often_Daoris_closes()
    {
        var held = new TaskCompletionSource();
        driver = new("alpha", handsBack: false, resumes: true, model: "alpha-model") { Adjusting = (_, _) => Task.FromResult(true) };
        beta = new("beta", model: "beta-model") { HandBackText = () => Pass };
        host = WithDriver(FakeClock.Lease, beta);
        var window = await Team("""
            "writer": { "cast": { "provider": "alpha", "model": "alpha-model", "effort": "high" } }, "reader": { "cast": { "provider": "beta" } }
            """);
        var task = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        var writer = (await Shown(window, task, t => t.Holder is not null)).Task!.Holder!;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == writer && r.Acts.Contains("move")));
        Assert.Null((await Press(window, writer, "move", new { provider = "alpha", model = "alpha-model", effort = "low" })).Refusal);
        var given = await Give(window, "名单.csv", "小满,3"u8.ToArray());
        driver.BeforeTurn = held.Task;
        await Quit();
        // The program that opens now stays in its turn.
        window = await Open();
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == writer && r.Acts.Contains("send")));
        Assert.Null((await Press(window, writer, "send", new { text = Change, materials = new[] { new { name = given.Name, text = "", file = given } } })).Refusal);
        await Until(window, () => alpha.Turns.Count == 2);

        for (var again = 3; again <= 6; again++)
        {
            await Quit();
            if (again == 6) (alpha.Tools, alpha.BeforeTurn) = ([(Session.HandBack, new { result = Notice })], null);
            window = await Open();
            await Until(window, () => alpha.Turns.Count == again);
        }

        var done = await Shown(window, task, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal((Notice, writer), (done.Task!.Result!.Text, "session/" + done.Task.Result.Writer));
        Assert.All(alpha.Starts.Skip(1), s => Assert.Equal(("low", "mark", alpha.Starts.First().Folder), (s.Cast.Effort, s.Mark, s.Folder)));
        Assert.Equal([Entry.Continue], alpha.Turns.Skip(2).Select(t => t.Input.Kind).Distinct());
        Assert.DoesNotContain(done.Task.Notes, n => n.Text.Contains("lost", StringComparison.Ordinal));
        Assert.Single(Written(WorkProtocol.Claimed));
        Assert.Contains(Change, Said(beta));
        Assert.Contains(given.Place, Said(beta));
    }

    [Fact]
    public async Task A_stop_pressed_as_Daoris_closes_still_ends_the_work_when_it_opens_again()
    {
        var window = await TwoMakers(writerStall: new TaskCompletionSource().Task);
        var task = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        await Until(window, () => alpha.Turns.Count == 1);
        var working = await Shown(window, task, t => t.Holder is not null);
        Assert.Null((await Press(window, task, "stop", version: working.Task!.Revision)).Refusal);
        await Quit();

        window = await Open();
        var stopped = await Shown(window, task, t => t is { Outcome.Key: "views.record.stopped", Holder: null });
        Assert.Null(stopped.Task!.Result);
        Assert.Single(alpha.Starts.Select(s => s.Session).Distinct());
        Assert.Empty(beta.Starts);
    }

    [Fact]
    public async Task A_writer_that_waits_for_a_colleague_gets_that_answer_after_Daoris_opens_again_and_nobody_is_asked_twice()
    {
        const string Asked = "先开场还是先等人？", Back = "先等人。";
        var held = new TaskCompletionSource();
        driver = new("alpha", handsBack: false, model: "alpha-model") { Tools = [("ask", new { role = "guest", text = Asked })] };
        beta = new("beta", held.Task, handsBack: false, model: "beta-model") { Saying = (_, _) => Back };
        var gamma = new Scripted("gamma", model: "gamma-model") { HandBackText = () => Pass };
        host = WithDriver(FakeClock.Lease, beta, gamma);
        var window = await Team("""
            "writer": { "delegates": [ { "role": "guest" } ] }, "guest": { "cast": { "provider": "beta" } }, "reader": { "cast": { "provider": "gamma" } }
            """);
        var task = "task/" + (await Press(window, "home", "open", new { brief = Words })).TaskId;
        var writer = (await Shown(window, task, t => t.Holder is not null)).Task!.Holder!;
        await Until(window, () => beta.Turns.Count == 1);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == writer && r.State?.Key != "views.state.Acting" && r.State?.Key != "views.state.Working"));
        alpha.Tools = [(Session.HandBack, new { result = Notice })];
        await Quit();

        window = await Open();
        await Until(window, () => beta.Turns.Count == 2 || alpha.Turns.Count == 2);
        held.SetResult();
        var done = await Shown(window, task, t => t.Outcome?.Key == "views.record.done");
        Assert.Equal(writer, "session/" + done.Task!.Result!.Writer);
        Assert.Equal(2, alpha.Turns.Count);
        Assert.StartsWith("Answer to", alpha.Turns.Last().Input.Text);
        Assert.EndsWith(Back, alpha.Turns.Last().Input.Text);
        Assert.Single(Written(RuntimeProtocol.Requested), m => m.Body!.Contains("\"colleague\":true"));
    }
}
