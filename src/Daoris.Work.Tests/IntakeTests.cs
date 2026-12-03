using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

public class IntakeTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static Scratch Cast(string cast = """{"role":"intake","place":"machine","agent":"claude","account":"any"}""")
    {
        var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), "{\"roles\":[" + cast + "]}");
        return s;
    }

    static string Pieces(params (string Repo, string Title)[] pieces) =>
        "YES [" + string.Join(",", pieces.Select(p => $$"""{"repo":"{{p.Repo}}","title":"{{p.Title}}","brief":"do it in {{p.Repo}}"}""")) + "]";

    [Fact]
    public async Task The_intake_is_told_each_registered_repository_with_its_path_and_its_prompt_row_names_them_with_no_path()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        var inquirer = ScriptedInquirer.Says(Pieces(("r", "Note in r")));
        await using var running = new Running(work, inquirer, clock);

        await new Intake(work, clock).AskAsync("add a note", work.Actors.Owner, new RepoId("r"),
            new Dictionary<string, string> { ["s"] = "/repos/second", ["r"] = "/repos/first" }, Ct);
        await Rows.Of(work, "session", 1);   // the intake's answer published its piece
        var rows = await Rows.Of(work, "question", 2);

        Assert.Contains("r: /repos/first\ns: /repos/second", Assert.Single(inquirer.Asked).Prompt);
        var asker = work.Actors.Get(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Actor)!;
        Assert.Equal((ActorKind.Job, Intake.Role), (asker.Kind, asker.Role));   // the intake's own actor, never Work's
        Assert.DoesNotContain("/repos/", System.Text.Json.JsonSerializer.Serialize(rows.Values));
        Assert.Contains("registered repositories:\nr\ns", rows.Values.Single(r => r.Kind == "prompt").Title.Authored);
    }

    [Theory]
    [InlineData("yes")]   // pressed on the owner's card once the vacancy ran out (no supervisor is cast), before the deadline
    [InlineData("no")]
    [InlineData("late")]   // nobody answers by the deadline
    public async Task Pieces_routed_only_to_a_repository_the_owner_did_not_name_are_each_judged_as_publishing_with_the_router_as_actor_and_with_none_published_the_ask_is_its_one_quest(string how)
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);   // no holder runs: only the test answers
        var routed = new TaskCompletionSource();   // the intake hands the quests on once it has routed an answer
        using var intake = new Intake(work, clock, (_, _) => { routed.TrySetResult(); return Task.CompletedTask; });
        await intake.AskAsync("add a note", work.Actors.Owner, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" }, Ct);
        var routing = new QuestionId(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject);
        await work.BindAsync(routing);

        await work.AnswerAsync(routing, Outcome.Pass, Pieces(("s", "Note in s"), ("s", "Index in s")), work.Holder(), Ct);
        await routed.Task.WaitAsync(stop.Token);   // its answer is routed: the pieces are asked and nothing of the routing runs on when the clock moves
        var judged = work.Bus.Journal().Where(p => p.Kind == "question.asked@1" && p.Subject != routing.Value).Select(p => work.QuestionOf(p.Subject)!).ToList();

        Assert.Equal(2, judged.Count);   // each piece its own question
        Assert.All(judged, q => Assert.Equal(("supervisor", "ask.part", work.Holder().Session, $"{q.Asked.Routing!.Title}\ndo it in s"), (q.Asked.Role, q.Asked.ActKind, work.Actors.Get(q.Asked.AskerActor!)!.Session, q.Asked.Evidence)));   // the seed's party (the router never answers for it), deciding on the piece as written
        Assert.All(judged, q => Assert.True(q.Asked.Deadline > q.VacantUntil));   // vacant, its exit reaches the owner before its deadline
        clock.Now += TimeSpan.FromHours(how == "late" ? 49 : 25);
        if (how != "late") foreach (var q in judged) await work.AnswerAsync(new QuestionId(q.Id), how == "yes" ? Outcome.Pass : Outcome.Refused, how, work.Actors.Owner, Ct);
        Assert.Equal(how == "yes" ? new[] { "Index in s", "Note in s" } : ["add a note"],(await Rows.Of(work, "session", how == "yes" ? 2 : 1)).Values.Select(q => q.Title.Authored!).Order());
        stop.Cancel();
        await timers;
    }

    [Fact]
    public async Task A_holder_of_answer_that_is_not_root_answers_a_vacant_intake_yet_each_piece_is_still_decided_so_a_deny_stops_it()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);
        await work.Access.SetAsync(new Daoris.Access.Rule("*", "ask.part", null, "machine", null, Daoris.Access.Effect.Deny, null, default, ""), work.Actors.Owner, Ct);
        await work.Access.SetAsync(new Daoris.Access.Rule("reader", Acts.Answer, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), work.Actors.Owner, Ct);
        var routed = new TaskCompletionSource();   // the intake hands the quests on once it has routed an answer
        using var intake = new Intake(work, clock, (_, _) => { routed.TrySetResult(); return Task.CompletedTask; });
        await intake.AskAsync("add a note", work.Actors.Owner, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" }, Ct);
        var routing = new QuestionId(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject);
        await work.BindAsync(routing);

        await work.AnswerAsync(routing, Outcome.Pass, Pieces(("s", "Note in s")), work.Holder(), Ct);
        await routed.Task.WaitAsync(stop.Token);
        Assert.DoesNotContain("Note in s", (await Rows.Of(work, "session", 1)).Values.Select(q => q.Title.Authored));   // the deny held: holding the answer is no root
        stop.Cancel();
        await timers;
    }

    [Fact]
    public async Task The_owners_own_answer_to_a_vacant_intake_publishes_its_pieces_whatever_a_rule_denies_since_root_is_never_evaluated()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);
        await work.Access.SetAsync(new Daoris.Access.Rule("*", "ask.part", null, "machine", null, Daoris.Access.Effect.Deny, null, default, ""), work.Actors.Owner, Ct);
        var routed = new TaskCompletionSource();   // the intake hands the quests on once it has routed an answer
        using var intake = new Intake(work, clock, (_, _) => { routed.TrySetResult(); return Task.CompletedTask; });
        await intake.AskAsync("add a note", work.Actors.Owner, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" }, Ct);
        var routing = new QuestionId(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject);
        await work.BindAsync(routing);

        await work.AnswerAsync(routing, Outcome.Pass, Pieces(("s", "Note in s")), work.Actors.Owner, Ct);   // the owner's own answer
        await routed.Task.WaitAsync(stop.Token);
        Assert.Single(work.Bus.Journal(), p => p.Kind == "question.asked@1");   // no piece was asked of anyone
        Assert.Equal(["Note in s"], (await Rows.Of(work, "session", 1)).Values.Select(q => q.Title.Authored!));
        stop.Cancel();
        await timers;
    }

    [Fact]
    public async Task An_ask_the_intake_is_still_routing_is_waiting_and_not_a_step_to_do()
    {
        using var s = Cast();
        var work = s.Work(new FakeClock());

        await new Intake(work, new FakeClock()).AskAsync("add a note", work.Actors.Owner, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first" }, Ct);

        Assert.Equal(RowState.Waiting, (await Rows.Of(work, "ask", 1)).Values.Single().State);
    }

    [Fact]
    public async Task Pieces_whose_titles_are_taken_or_equal_are_made_unique_before_any_is_published_so_none_is_left_without_a_line()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        var inquirer = ScriptedInquirer.Says(Pieces(("r", "Add the note"), ("r", "Add the note"), ("r", "Fresh")));
        await using var running = new Running(work, inquirer, clock);
        var earlier = await work.SayAsync("earlier", work.Actors.Owner, Ct);
        await work.OpenAsync(earlier, new RepoId("r"), "add the note", "an open quest of the same title", work.Actors.Owner, Ct);

        await new Intake(work, clock).AskAsync("add a note", work.Actors.Owner, new RepoId("r"),
            new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" }, Ct);

        var titles = (await Rows.Of(work, "session", 4)).Values.Select(r => r.Title.Authored!.Trim().ToLowerInvariant()).ToList();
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

        Assert.Empty(await new Intake(work, clock).AskAsync("add a note", work.Actors.Owner, new RepoId("r"), registered, Ct).WaitAsync(TimeSpan.FromSeconds(20)));
        var asked = work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject;
        await work.AnswerAsync(new QuestionId(asked), Outcome.Pass, Pieces(("r", "Note in r")), work.Actors.Owner, Ct);
        Assert.Equal("Note in r", Assert.Single(await Rows.Of(work, "session", 1)).Value.Title.Authored);

        Assert.Empty(await new Intake(work, clock).AskAsync("fix the docs" + string.Concat(Enumerable.Repeat(" carefully", 12)), work.Actors.Owner, new RepoId("r"), registered, Ct).WaitAsync(TimeSpan.FromSeconds(20)));
        clock.Now += TimeSpan.FromMinutes(31);   // nobody answers it by its deadline
        var quests = await Rows.Of(work, "session", 2);
        Assert.Equal((true, "修复 " + new string('页', 37) + "…"), (quests.Values.Any(q => q.Title.Authored == "fix the docs" + string.Concat(Enumerable.Repeat(" carefully", 6)) + "…"), Intake.Titled("修复 " + new string('页', 60))));   // a long first line is cut at a word and says so, a wide one by its width, never at an early space
        stop.Cancel();
        await timers;
    }

    [Fact]
    public async Task A_piece_answered_but_not_yet_routed_is_still_in_flight_so_a_no_beside_a_yes_publishes_no_fallback_quest()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);
        var routed = new TaskCompletionSource();
        var intake = new Intake(work, clock, (_, _) => { routed.TrySetResult(); return Task.CompletedTask; });
        await intake.AskAsync("add a note", work.Actors.Owner, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first", ["s"] = "/repos/second" }, Ct);
        var routing = new QuestionId(work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject);
        await work.BindAsync(routing);
        await work.AnswerAsync(routing, Outcome.Pass, Pieces(("s", "Note in s"), ("s", "Index in s")), work.Holder(), Ct);
        await routed.Task.WaitAsync(stop.Token);
        intake.Dispose();   // both pieces are answered while no intake hears; the test routes them in turn
        var judged = work.Bus.Journal().Where(p => p.Kind == "question.asked@1" && p.Subject != routing.Value).Select(p => work.QuestionOf(p.Subject)!).ToList();
        clock.Now += TimeSpan.FromHours(25);
        await work.AnswerAsync(new QuestionId(judged[0].Id), Outcome.Refused, "no", work.Actors.Owner, Ct);
        await work.AnswerAsync(new QuestionId(judged[1].Id), Outcome.Pass, "yes", work.Actors.Owner, Ct);

        await intake.RouteAsync(judged[0].Id, Ct);   // the no is routed first, the yes answered and not yet routed
        await intake.RouteAsync(judged[1].Id, Ct);

        Assert.Equal([judged[1].Asked.Routing!.Title!], (await Rows.Of(work, "session", 1)).Values.Select(q => q.Title.Authored!));   // the one piece the owner wanted; nothing in r
        Assert.Single(work.SessionTitles());
        stop.Cancel();
        await timers;
    }

    [Fact]
    public async Task An_answer_heard_again_after_the_hand_on_failed_publishes_nothing_more_and_hands_on_the_quests_the_first_hearing_published()
    {
        using var s = Cast();
        var clock = new FakeClock();
        var work = s.Work(clock);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var timers = work.Bus.RunAsync(stop.Token);
        var handed = new List<SessionId>();
        var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var intake = new Intake(work, clock, (routed, _) =>
        {
            lock (handed) handed.AddRange(routed.Select(r => r.Session));
            if (handed.Count == 1) throw new IOException("the first hearing ends before the quests' lines start");   // as a host killed there would
            heard.TrySetResult();
            return Task.CompletedTask;
        });
        await intake.AskAsync("add a note", work.Actors.Owner, new RepoId("r"), new Dictionary<string, string> { ["r"] = "/repos/first" }, Ct);
        var asked = work.Bus.Journal().Single(p => p.Kind == "question.asked@1").Subject;
        var parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        work.Bus.ParkedChanged += () => { if (work.Bus.Parked.Any(p => p.Subject == asked)) parked.TrySetResult(); };
        await work.AnswerAsync(new QuestionId(asked), Outcome.Pass, Pieces(("r", "Note in r")), work.Actors.Owner, Ct);
        await parked.Task.WaitAsync(stop.Token);   // its retry is set from the clock as it stands

        clock.Now += TimeSpan.FromMinutes(2);   // the bus delivers the parked answer again
        await heard.Task.WaitAsync(stop.Token);

        Assert.Single(work.SessionTitles());
        Assert.Equal(2, handed.Count);
        Assert.Single(handed.Distinct());
        stop.Cancel();
        await timers;
    }
}
