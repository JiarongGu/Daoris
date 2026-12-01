using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class IntakeTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly IReadOnlyList<Requirement> Requirements = [new Requirement("a note is added", null)];

    static Scratch Cast(string cast = """{"role":"intake","place":"machine","agent":"claude","account":"any"}""")
    {
        var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), "{\"roles\":[" + cast + "]}");
        return s;
    }

    static string Pieces(params (string Repo, string Title)[] pieces) =>
        "YES [" + string.Join(",", pieces.Select(p => $$"""{"repo":"{{p.Repo}}","title":"{{p.Title}}","brief":"do it in {{p.Repo}}"}""")) + "]";

    [Fact]
    public async Task The_intake_is_told_each_registered_repository_with_its_path_so_it_can_read_its_declaration()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        var inquirer = ScriptedInquirer.Says(Pieces(("r", "Note in r")));
        await using var running = new Running(work, inquirer, clock);

        await new Intake(work, clock).AskAsync("add a note", Requirements, new RepoId("r"),
            new Dictionary<string, string> { ["s"] = "/repos/second", ["r"] = "/repos/first" }, Ct);
        await Rows.Of(work, "quest", 1);   // the intake's answer published its piece

        var prompt = Assert.Single(inquirer.Asked).Prompt;
        Assert.Contains("r: /repos/first\ns: /repos/second", prompt);
        var asker = work.Actors.Get(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Actor)!;
        Assert.Equal((ActorKind.Job, Intake.Role), (asker.Kind, asker.Role));   // the intake's own actor, never Work's
    }

    [Fact]
    public async Task The_intakes_prompt_row_names_the_repositories_and_holds_no_path_while_the_agent_is_still_told_the_paths()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        var inquirer = ScriptedInquirer.Says(Pieces(("r", "Note in r")));
        await using var running = new Running(work, inquirer, clock);

        await new Intake(work, clock).AskAsync("add a note", Requirements, new RepoId("r"),
            new Dictionary<string, string> { ["s"] = "/repos/second", ["r"] = "/repos/first" }, Ct);
        await Rows.Of(work, "quest", 1);
        var rows = await Rows.Of(work, "question", 2);

        var said = System.Text.Json.JsonSerializer.Serialize(rows.Values);
        Assert.DoesNotContain("/repos/", said);
        Assert.Contains("/repos/first", Assert.Single(inquirer.Asked).Prompt);
        Assert.Contains("registered repositories", rows.Values.Single(r => r.Kind == "prompt").Detail!.Authored);
        Assert.Contains("s", rows.Values.Single(r => r.Kind == "prompt").Detail!.Authored);
    }

    [Fact]
    public async Task An_ask_the_intake_is_still_routing_is_waiting_and_not_a_step_to_do()
    {
        using var s = Cast();
        var work = s.Work(new FakeClock());

        await new Intake(work, new FakeClock()).AskAsync("add a note", Requirements, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first" }, Ct);

        Assert.Equal(RowState.Waiting, (await Rows.Of(work, "ask", 1)).Values.Single().State);
    }

    [Fact]
    public async Task Pieces_whose_titles_are_taken_or_equal_are_made_unique_before_any_is_published_so_none_is_left_without_a_line()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        var inquirer = ScriptedInquirer.Says(Pieces(("r", "Add the note"), ("s", "Add the note"), ("r", "Fresh")));
        await using var running = new Running(work, inquirer, clock);
        var earlier = await work.AskAsync("earlier", Requirements, Ct);
        await work.PublishAsync(earlier, new RepoId("r"), "add the note", "an open quest of the same title", Ct);

        await new Intake(work, clock).AskAsync("add a note", Requirements, new RepoId("r"),
            new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" }, Ct);

        var titles = (await Rows.Of(work, "quest", 4)).Values.Select(r => r.Title.Authored!.Trim().ToLowerInvariant()).ToList();
        Assert.Equal(4, titles.Distinct().Count());
        Assert.Contains("fresh", titles);
    }
    [Fact]
    public async Task An_ask_returns_at_once_its_intakes_answer_publishes_the_pieces_once_and_one_left_unanswered_falls_back_to_its_repository_at_the_deadline()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);   // no holder runs: only the test answers
        var registered = new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" };

        Assert.Empty(await new Intake(work, clock).AskAsync("add a note", Requirements, new RepoId("r"), registered, Ct).WaitAsync(TimeSpan.FromSeconds(20)));
        var asked = work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject;
        await work.AnswerAsync(new QuestionId(asked), Outcome.Pass, Pieces(("s", "Note in s")), work.Actors.Owner, Ct);
        Assert.Equal("Note in s", Assert.Single(await Rows.Of(work, "quest", 1)).Value.Title.Authored);

        Assert.Empty(await new Intake(work, clock).AskAsync("fix the docs", Requirements, new RepoId("r"), registered, Ct).WaitAsync(TimeSpan.FromSeconds(20)));
        clock.Now += TimeSpan.FromMinutes(31);   // nobody answers it by its deadline
        var quests = await Rows.Of(work, "quest", 2);
        Assert.Contains(quests.Values, q => q.Title.Authored == "fix the docs");
        var taken = Assert.Single(work.Bus.Journal(), p => p.Kind == "question.taken@1" && p.Subject == asked);   // the answer was taken once, after the pieces were published
        Assert.Equal(work.Bus.Journal().Single(p => p.Kind == "question.asked@1" && p.Subject == asked).Actor, taken.Actor);   // by the asker's own actor
        stop.Cancel();
        await timers;
    }

    [Fact]
    public async Task An_answer_heard_again_before_its_receipt_publishes_nothing_more_and_hands_on_the_quests_the_first_hearing_published()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);
        var handed = new List<QuestId>();
        var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var intake = new Intake(work, clock, (routed, _) =>
        {
            lock (handed) handed.AddRange(routed.Select(r => r.Quest));
            if (handed.Count == 1) throw new IOException("the first hearing ends before its receipt");   // as a host killed there would
            heard.TrySetResult();
            return Task.CompletedTask;
        });
        await intake.AskAsync("add a note", Requirements, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first" }, Ct);
        var asked = work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject;
        var parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        work.Bus.ParkedChanged += () => { if (work.Bus.Parked.Any(p => p.Subject == asked)) parked.TrySetResult(); };
        await work.AnswerAsync(new QuestionId(asked), Outcome.Pass, Pieces(("r", "Note in r")), work.Actors.Owner, Ct);
        await parked.Task.WaitAsync(stop.Token);   // its retry is set from the clock as it stands

        clock.Now += TimeSpan.FromMinutes(2);   // the bus delivers the parked answer again
        await heard.Task.WaitAsync(stop.Token);

        Assert.Single(work.QuestTitles());
        Assert.Equal(2, handed.Count);
        Assert.Single(handed.Distinct());
        stop.Cancel();
        await timers;
    }
}
