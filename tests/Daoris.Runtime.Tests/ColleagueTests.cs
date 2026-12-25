using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Xunit;
using Xunit.Abstractions;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

// Agents turn to one another with nothing set up for it (note 118): the tools are there, whoever is asked can be found, and an answer comes back or it is
// said at once that none will.
public sealed class ColleagueTests(ITestOutputHelper output)
{
    const string Team = """
        {
          "version": 1,
          "defaults": { "cast": { "provider": "scripted" } },
          "roles": {
            "builder": { "instructions": "Build it.", "delegates": [{ "role": "reviewer" }] },
            "reviewer": { "description": "Checks the work.", "instructions": "Check it.", "cast": { "provider": "second" },
              "delegates": [{ "role": "builder" }, { "role": "writer" }] },
            "writer": { "cast": { "provider": "third" } }
          }
        }
        """;
    // The same team, with a queue its reviewers serve.
    static readonly string Served = Team.Replace("\"version\": 1,", """
        "version": 1,
        "doors": { "review": { "kind": "work.ask.reviewer@1", "is": "own" } },
        "queues": { "reviews": "work.ask.reviewer@1" },
        """).Replace("\"description\": \"Checks the work.\",", "\"description\": \"Checks the work.\", \"queues\": { \"reviews\": true },");

    readonly Scripted builder = Held(), reviewer = Held("second"), writer = Held("third");

    Task<Rig> Open(string settings = Team) => Rig.Open(settings, null, builder, reviewer, writer);

    static void Asks(Scripted driver, object question, int turn = 1, int run = 1) => driver.Current.Report(
        new Report.ActProposed(new(run, turn, "q"), ActClass.Door, Session.Ask, JsonSerializer.Serialize(question)));

    static void Says(Scripted driver, string text)
    {
        driver.Current.Text(text);
        driver.Current.End("yielded");
    }

    // What came of the session's latest act: the refusal it was given, or who took the question.
    static async Task<string> Refused(Rig rig, string id, long after = 0)
    {
        var outcome = (await rig.Until(m => Rig.Written(ActOutcome, id)(m) || Asking(m, id), after))[^1];
        Assert.Equal("refused", Rig.Body(outcome)["end"]?.GetValue<string>());
        return Rig.Body(outcome)["result"]!["text"]!.GetValue<string>();
    }

    static SessionTable Folded(Rig rig)
    {
        var table = new SessionTable(StringComparer.Ordinal);
        foreach (var row in rig.Record())
            if (row.Message.Kind is Requested or Opened or Entered or RuntimeProtocol.RunOpening or RunOpened or RunClosed or TurnStarted or TurnRan or TurnEnded or ActIntent
                or ActOutcome or QuestionSent or Answered or Became or Closed) table = table.Fold(SessionFact.Read(row.Message), row.Seq, row.At);
        return table;
    }

    static bool Asking(Stored m, string id) =>
        m.Message.Kind == Requested && Rig.Body(m)["parent"]?["session"]?.GetValue<string>() == id;

    static async Task<string> Colleague(Rig rig, string id, long after = 0)
    {
        var start = (await rig.Until(m => Asking(m, id) || Rig.Written(ActOutcome, id)(m), after))[^1];
        Assert.True(Asking(start, id), start.Message.Body);
        await rig.Ran(start.Message.Subject, 1);
        return start.Message.Subject;
    }

    async Task<(string Id, string Colleague)> Asked(Rig rig)
    {
        var id = await rig.Running();
        Asks(builder, new { text = "Does it hold?", role = "reviewer" });
        return (id, await Colleague(rig, id));
    }

    [Fact]
    public async Task Moving_while_waiting_for_a_colleague_starts_the_next_turn_with_their_answer()
    {
        await using var rig = await Open(Team.Replace("""{ "provider": "scripted" }""",
            """{ "provider": "scripted", "next": [{ "provider": "third" }] }"""));
        var (id, colleague) = await Asked(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        Assert.Equal(CarriedOut, (await rig.Call(Move, id)).Reply?.Message.Kind);
        var moved = await Decision(rig, id, Moved);
        var next = (await rig.Until(m => Rig.Written(TurnStarted, id)(m) || Rig.Became(id, SessionState.WaitingOnPerson)(m), moved.Seq))[^1];
        Assert.True(Rig.Became(id, SessionState.WaitingOnPerson)(next), next.Message.Body);
        Says(reviewer, "It holds.");
        Assert.Equal(Question.Headed(colleague, colleague, "It holds."), (await rig.Input(id, 2, writer)).Text);
        Assert.Single(writer.Turns);
    }

    [Fact]
    public async Task Every_role_is_offered_asking_and_helpers_and_told_who_is_there()
    {
        await using var rig = await Open(Team.Replace("\"cast\": { \"provider\": \"scripted\" }",
            "\"cast\": { \"provider\": \"scripted\", \"next\": [{ \"provider\": \"second\", \"model\": \"small\" }] }"));
        await rig.Running();
        var start = Assert.Single(builder.Starts);
        Assert.Equal([Session.Ask, Session.HandBack, Session.HelperStart, "reassign", "status"], start.Doors.Keys);
        // No deadline has to be worked out, and what can be named is written where it is asked for.
        var ask = start.Doors[Session.Ask];
        Assert.Equal(["text"], ask.InputSchema.GetProperty("required").EnumerateArray().Select(v => v.GetString()));
        Assert.All(ask.InputSchema.GetProperty("properties").EnumerateObject(), p => Assert.True(p.Value.TryGetProperty("description", out _), p.Name));
        var helper = start.Doors[Session.HelperStart].Description;
        Assert.Contains("scripted", helper);
        Assert.Contains("second", helper);
        Assert.Contains("small", helper);
    }

    // A role named for one room of a workspace is turned to there, and nowhere else.
    [Theory]
    [InlineData("beds")]
    [InlineData("paths")]
    public async Task A_colleague_named_for_one_room_is_brought_into_that_room_alone(string room)
    {
        await using var rig = await Open(Team.Replace("""[{ "role": "reviewer" }]""", """[{ "role": "reviewer", "workspace": "garden", "room": "beds" }]"""));
        var start = rig.Starting("build");
        var opened = await rig.Window.CallAsync(start with { Attrs = start.Attrs.With("workspace", "garden").With("room", room) }).WaitAsync(Patience.Token);
        var id = ((Value.Text)opened.Reply!.Message.Attrs["session"]!).V;
        await rig.Ran(id, 1);
        Asks(builder, new { text = "Does it hold?", role = "reviewer" });
        if (room != "beds") Assert.Contains("works elsewhere for you. Hand it a part there with split, if you have the tool", await Refused(rig, id));
        else
        {
            await Colleague(rig, id);
            Assert.Equal(new Configuration.Place("garden", Room: "beds"), rig.Record().Where(m => Asking(m, id)).Select(m => ((SessionFact.Requested)SessionFact.Read(m.Message)).Place).Single());
        }
    }

    [Fact]
    public async Task A_question_for_a_role_nobody_serves_brings_in_a_colleague_of_that_role_whose_answer_comes_back()
    {
        await using var rig = await Open();
        var (id, colleague) = await Asked(rig);
        var record = rig.Record();
        var start = Rig.Body(record.Single(m => Asking(m, id)));
        Assert.Equal(("reviewer", "Does it hold?"), (start["role"]!.GetValue<string>(), start["brief"]!.GetValue<string>()));
        // It is a colleague, not a copy of the asker: its own instructions, provider and people it may turn to.
        var told = Rig.Body(record.First(Rig.Written(Entered, colleague)))["entry"]!["text"]!.GetValue<string>();
        Assert.StartsWith("Check it.", told);
        Assert.DoesNotContain("Build it.", told);
        Assert.Contains("- writer", told);
        Assert.Equal(Assert.Single(builder.Starts).Folder, Assert.Single(reviewer.Starts).Folder);
        var standing = Standing.Of(Folded(rig).Sessions[id]);
        Assert.Equal((Stand.Colleague, $"session/{colleague}"), (standing.Is, standing.On));

        Says(reviewer, "It holds.");

        var answer = await rig.Input(id, 2, builder);
        Assert.Equal((Entry.Answer, Question.Headed(colleague, colleague, "It holds.")), (answer.Kind, answer.Text));
        var receipt = Assert.Single(builder.Results);
        Assert.StartsWith($"Question {colleague} registered.", receipt);
        Assert.Contains("automatically", receipt);
        Assert.Contains("end this turn", receipt);
        await rig.Until(Rig.Became(colleague, SessionState.Done));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is QuestionSent or WorkAsk);
    }

    [Fact]
    public async Task A_restart_loses_neither_the_question_nor_who_was_working_on_it()
    {
        await using var rig = await Open();
        var (id, colleague) = await Asked(rig);
        await using var again = await rig.Restart();
        await again.Ran(colleague, 2);
        Says(reviewer, "It holds.");
        Assert.Equal(Question.Headed(colleague, colleague, "It holds."), (await again.Input(id, 2, builder)).Text);
        Assert.Single(again.Record(), m => Asking(m, id));
    }

    [Fact]
    public async Task A_question_nobody_can_take_is_refused_at_once_and_says_who_can_be_asked()
    {
        await using var rig = await Open();
        var id = await rig.Running();
        Asks(builder, new { text = "How should it read?", role = "writer" });
        var why = await Refused(rig, id);
        Assert.Contains("writer", why);
        Assert.Contains("reviewer", why);
        Assert.Contains(Session.HelperStart, why);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is QuestionSent || Asking(m, id));
    }

    [Fact]
    public async Task A_colleague_who_is_free_takes_the_question_and_only_when_none_is_does_another_come()
    {
        await using var rig = await Open(Served);
        var free = await rig.Running("review", role: "reviewer");
        await rig.Yield(free, reviewer.Current);
        var id = await rig.Running();
        Asks(builder, new { text = "Does it hold?", role = "reviewer" });
        await rig.Ran(free, 2);
        Assert.Equal(Rig.From(id, "Does it hold?"), reviewer.Turns.Last().Input.Text);
        // The one there is at work now, so the next question does not queue behind it.
        var next = await rig.SayAndRun(id, "and the other side", 2);
        Asks(builder, new { text = "And the other side?", role = "reviewer" }, 2);
        await Colleague(rig, id, next.Seq);
        Assert.Equal("And the other side?", reviewer.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_question_does_not_go_round_to_the_role_it_came_from()
    {
        await using var rig = await Open();
        var (id, colleague) = await Asked(rig);
        Asks(reviewer, new { text = "Which side?", role = "builder" });
        var why = await Refused(rig, colleague);
        Assert.Contains(SessionPrefix + id, why);
        Assert.Single(rig.Record(), m => m.Message.Kind == Requested && Rig.Body(m)["parent"] is not null);
    }

    [Fact]
    public async Task A_colleague_asks_the_one_who_asked_it_and_goes_on_with_what_it_hears()
    {
        await using var second = await Open();
        var (asker, asked) = await Asked(second);
        Asks(reviewer, new { text = "Which side?", session = SessionPrefix + asker });
        Assert.Equal(Rig.From(asked, "Which side?"), (await second.Input(asker, 2, builder)).Text);
        Says(builder, "The left one.");
        Assert.EndsWith("The left one.", (await second.Input(asked, 2, reviewer)).Text);
        Says(reviewer, "It holds.");
        Assert.Equal(Question.Headed(asked, asked, "It holds."), (await second.Input(asker, 3, builder)).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_answer_waits_for_what_the_one_asked_has_to_find_out_first(bool helper)
    {
        await using var rig = await Open();
        var target = await rig.Running("review", role: "reviewer");
        await rig.Yield(target, reviewer.Current);
        var id = await rig.Running();
        Asks(builder, new { text = "Does it hold?", session = target });
        await rig.Ran(target, 2);
        reviewer.Current.Text("Let me find out.");
        if (helper)
            reviewer.Current.Report(new Report.ActProposed(new(1, 2, "h"), ActClass.Door, Session.HelperStart, """{"brief":"How does it read?","provider":"third"}"""));
        else Asks(reviewer, new { text = "How does it read?", role = "writer" }, 2);
        var found = await Colleague(rig, target);
        Assert.DoesNotContain(rig.Record(), Rig.Written(Answered, id).Invoke);
        Says(writer, "Well.");
        Assert.EndsWith("Well.", (await rig.Input(target, 3, reviewer)).Text);
        Says(reviewer, "It holds and reads well.");
        Assert.EndsWith("\nIt holds and reads well.", (await rig.Input(id, 2, builder)).Text);
        Assert.Single(rig.Record(), Rig.Written(Answered, id).Invoke);
        await rig.Until(Rig.Became(found, SessionState.Done));
    }

    [Fact]
    public async Task Two_sessions_never_wait_for_each_other()
    {
        await using var rig = await Open();
        var target = await rig.Running("review", role: "reviewer");
        await rig.Yield(target, reviewer.Current);
        var id = await rig.Running();
        Asks(builder, new { text = "Does it hold?", session = target });
        await rig.Ran(target, 2);
        // The asker is free to answer in the meantime, so asking back is no ring.
        Asks(reviewer, new { text = "Which side?", session = id }, 2);
        var second = await rig.Ran(id, 2);
        Asks(builder, new { text = "Which do you mean?", session = target }, 2);
        var why = await Refused(rig, id, second.Seq);
        Assert.Contains("waits for you", why);
    }

    [Theory]
    [InlineData("itself")]
    [InlineData("nobody")]
    [InlineData("over")]
    [InlineData("stopped")]
    public async Task A_session_that_cannot_answer_is_refused_at_once(string which)
    {
        await using var rig = await Open();
        var over = await rig.Running("review", role: "reviewer");
        if (which == "stopped") Assert.Equal(CarriedOut, (await rig.Call(Stop, over)).Reply?.Message.Kind);
        else reviewer.Current.Report(new Report.ActProposed(new(1, 1, "done"), ActClass.Door, Session.HandBack, "checked"));
        await rig.Until(Rig.Became(over, which == "stopped" ? SessionState.Stopped : SessionState.Done));
        var id = await rig.Running();
        Asks(builder, new { text = "Does it hold?", session = which switch { "itself" => id, "nobody" => "999999", _ => over } });
        Assert.Contains(which switch { "itself" => "your own", "over" => "has ended", "stopped" => "is stopped", _ => "no session" }, await Refused(rig, id));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is QuestionSent);
    }

    // What the latest one brought in was given: what stood there before the question, and the question itself.
    static (string Lines, string Question) Handed(Scripted driver) =>
        (string.Join("\n", driver.Starts.Last().Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text)), driver.Turns.Last().Input.Text);

    [Fact]
    public async Task A_colleague_asked_on_knows_what_was_said_also_after_a_restart_and_one_asked_by_role_starts_fresh()
    {
        await using var rig = await Open();
        var (id, first) = await Asked(rig);
        Says(reviewer, "It holds, by two bolts.");
        // The answer itself says how to go on from it.
        Assert.StartsWith($"Answer to {first} (for more, ask session \"{first}\")\n", (await rig.Input(id, 2, builder)).Text);

        var before = rig.Record()[^1].Seq;
        Asks(builder, new { text = "And in the wind?", session = SessionPrefix + first }, 2);
        var second = await Colleague(rig, id, before);
        Assert.NotEqual(first, second);
        Assert.Equal(("Does it hold?\nIt holds, by two bolts.", $"[from session:{id}]\nAnd in the wind?"), Handed(reviewer));
        Assert.StartsWith("Check it.", reviewer.Starts.Last().Window[0].Text);

        // The one who took it up goes on where it was, and so does whoever is asked next, whichever of the answers is named.
        await using var again = await rig.Restart();
        await again.Ran(second, 2);
        Says(reviewer, "Up to a storm.");
        Assert.EndsWith("\nUp to a storm.", (await again.Input(id, 3, builder)).Text);
        before = again.Record()[^1].Seq;
        Asks(builder, new { text = "And in a storm?", session = first }, 3, 2);
        var third = await Colleague(again, id, before);
        Assert.Contains("Up to a storm.", Handed(reviewer).Lines);
        Assert.Contains("two bolts", Handed(reviewer).Lines);
        Says(reviewer, "No.");
        Assert.EndsWith("\nNo.", (await again.Input(id, 4, builder)).Text);
        Assert.Equal(3, again.Record().Count(m => Asking(m, id)));
        await again.Until(Rig.Became(third, SessionState.Done));

        before = again.Record()[^1].Seq;
        Asks(builder, new { text = "Does it hold?", role = "reviewer" }, 4, 2);
        await Colleague(again, id, before);
        Assert.Equal(("", "Does it hold?"), Handed(reviewer));
    }

    [Fact]
    public async Task One_still_answering_and_ones_own_earlier_self_are_not_asked_on()
    {
        await using var rig = await Open();
        var (id, first) = await Asked(rig);
        var before = (await rig.SayAndRun(id, "and the wind", 2)).Seq;
        Asks(builder, new { text = "And in the wind?", session = first }, 2);
        var busy = await Refused(rig, id, before);
        Assert.Contains("still answering", busy);
        Assert.Contains("reviewer", busy);
        Says(reviewer, "It holds.");
        await rig.Input(id, 3, builder);
        before = rig.Record()[^1].Seq;
        Asks(builder, new { text = "And in the wind?", session = first }, 3);
        var second = await Colleague(rig, id, before);
        before = rig.Record()[^1].Seq;
        Asks(reviewer, new { text = "Did it?", session = first });
        Assert.Contains("is you, earlier", await Refused(rig, second, before));
        Assert.Equal(2, rig.Record().Count(m => m.Message.Kind == Requested && Rig.Body(m)["parent"] is not null));
    }

    // It never read the question, so there is nothing to go on from. The one before it still knows all that was said.
    [Fact]
    public async Task One_who_could_not_even_start_does_not_stand_between_the_asker_and_the_one_who_answered()
    {
        await using var rig = await Open();
        var (id, first) = await Asked(rig);
        Says(reviewer, "It holds, by two bolts.");
        await rig.Input(id, 2, builder);
        reviewer.BeforeReady = Task.FromException(new InvalidOperationException("signed out"));
        Asks(builder, new { text = "And in the wind?", session = first }, 2);
        Assert.Contains("signed out", (await rig.Input(id, 3, builder)).Text);
        reviewer.BeforeReady = null;
        var before = rig.Record()[^1].Seq;
        Asks(builder, new { text = "And in the wind?", session = first }, 3);
        await Colleague(rig, id, before);
        Assert.Equal(("Does it hold?\nIt holds, by two bolts.", $"[from session:{id}]\nAnd in the wind?"), Handed(reviewer));
    }

    // Whoever goes on with the work goes on with the colleague too, where its role may ask that one at all.
    [Theory]
    [InlineData("builder")]
    [InlineData("writer")]
    public async Task Someone_else_goes_on_with_a_colleague_where_their_role_may_ask_it(string role)
    {
        await using var rig = await Open();
        var (id, first) = await Asked(rig);
        Says(reviewer, "It holds, by two bolts.");
        await rig.Input(id, 2, builder);
        await rig.Yield(id, builder.Current);
        var next = await rig.Running("go on with it", role: role);
        var before = rig.Record()[^1].Seq;
        Asks(role == "builder" ? builder : writer, new { text = "Which bolts?", session = first });
        if (role == "writer") Assert.Contains("reviewer", await Refused(rig, next, before));
        else
        {
            await Colleague(rig, next, before);
            Assert.Equal(("Does it hold?\nIt holds, by two bolts.", $"[from session:{next}]\nWhich bolts?"), Handed(reviewer));
        }
    }

    [Fact]
    public async Task A_long_exchange_makes_room_and_goes_on()
    {
        var wordy = new Scripted("second", new TaskCompletionSource().Task, model: "asked");
        await using var rig = await Rig.Open(Team, new Policy(Rig.Ending) { Reserve = 32_000 - 1000 }, builder, wordy, writer);
        var id = await rig.Running();
        Asks(builder, new { text = "Does it hold?", role = "reviewer" });
        var first = await Colleague(rig, id);
        foreach (var part in (string[])["Read the plans.", "Read the bolts.", "It holds."]) wordy.Current.Text(part, 300);
        wordy.Current.End("yielded");
        await rig.Input(id, 2, builder);
        var before = rig.Record()[^1].Seq;
        Asks(builder, new { text = "And in the wind?", session = first }, 2);
        var second = await Colleague(rig, id, before);
        Assert.Equal(Entry.Summarise, wordy.Turns.Last().Input.Kind);
        Says(wordy, "Plans and bolts were read. It holds.");
        await rig.Ran(second, 2);
        Assert.Equal("Does it hold?\nPlans and bolts were read. It holds.", Handed(wordy).Lines);
        Assert.EndsWith("And in the wind?", Handed(wordy).Question);
    }

    // A window of 200,000. The first question takes 150,000 of notes, and each one after it a plan of 12,000, notes of 40,000 and a short answer.
    [Fact]
    public async Task One_asked_on_again_and_again_goes_on_from_the_room_already_made()
    {
        const int Times = 8;
        await using var rig = await Open();
        var (id, last) = await Asked(rig);
        foreach (var part in (string[])["The plans.", "The bolts.", "The wall."]) reviewer.Current.Text(part, 50_000);
        Says(reviewer, "Answer 0.");
        var (answered, stopped) = (0, "");
        while (answered < Times)
        {
            var n = answered + 1;
            Assert.EndsWith($"\nAnswer {answered}.", (await rig.Input(id, n + 1, builder)).Text);
            var before = rig.Record()[^1].Seq;
            Asks(builder, new { text = $"Question {n}?", session = last }, n + 1);
            last = await Colleague(rig, id, before);
            var turn = 1;
            if (reviewer.Turns.Last().Input.Kind == Entry.Summarise)
            {
                reviewer.Current.Text($"Summary {n}.", 1_000);
                reviewer.Current.End("yielded");
                var next = (await rig.Until(m => Rig.Written(Closed, last)(m) || Rig.Written(TurnRan, last)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2))[^1];
                if (next.Message.Kind == Closed)
                {
                    stopped = Rig.Body(next)["failed"]!.ToString();
                    break;
                }
                turn = 2;
            }
            var plan = new ActId(reviewer.Starts.Last().Run, turn, "plan");
            reviewer.Current.Report(new Report.ActProposed(plan, ActClass.Read, null, $"plan-{n}.md"));
            reviewer.Current.Report(new Report.ActDone(plan, $"Plan {n}: " + new string('x', 2_000), 12_000));
            reviewer.Current.Text($"Notes {n}.", 40_000);
            Says(reviewer, $"Answer {n}.");
            await rig.Until(Rig.Became(last, SessionState.Done));
            answered = n;
        }

        var asked = rig.Record().Where(m => Asking(m, id)).Select(m => m.Message.Subject).ToHashSet();
        var runs = rig.Record().Where(m => m.Message.Kind == RunOpened && asked.Contains(m.Message.Subject)).Select(m => (SessionFact.RunOpened)SessionFact.Read(m.Message)).ToArray();
        var summaries = runs.Where(r => r.Summary is not null).ToArray();
        var copied = rig.Record().Where(m => m.Message.Kind == Branched).Sum(m => m.Message.Body.Length);
        var figures = $"{answered} of {Times} further questions answered{(stopped.Length > 0 ? $" ({stopped})" : "")}: {summaries.Length} summaries read {summaries.Sum(r => r.Fill)}, "
            + $"{runs.Length - summaries.Length} runs of work opened with {runs.Except(summaries).Sum(r => r.Fill)}, {copied} characters copied";
        output.WriteLine(figures);
        Assert.True(answered == Times && summaries.Length <= 2, figures);

        // Each question stands in its own words, with the answer to it, and so does the plan that was read for the one before.
        var had = reviewer.Starts.Last().Window.Select(e => e.Text).ToArray();
        for (var n = 1; n < Times; n++) Assert.Equal((1, 1), (had.Count(t => t.EndsWith($"\nQuestion {n}?") || t == $"Question {n}?"), had.Count(t => t == $"Answer {n}.")));
        Assert.Contains(had, t => t.StartsWith($"Plan {Times - 1}: ") && t.Length > 2_000);
        Assert.DoesNotContain("The plans.", had);
        // What was summed up is still whole on the record of the last one, and read again from there it comes to the same window.
        var table = rig.Record().Where(m => SessionFact.Watched.Contains(m.Message.Kind)).Aggregate(new SessionTable(StringComparer.Ordinal), (t, m) => t.Fold(SessionFact.Read(m.Message), m.Seq, m.At));
        Assert.Contains(table.Sessions[last].Entries, e => e.Text == "The plans.");
        Assert.Equal(had, table.Sessions[last].Assemble().Entries.Select(e => e.Text).Take(had.Length));
        // So does whoever has nothing but the record, summaries and all.
        var copy = ((SessionFact.Branched)SessionFact.Read(rig.Record().Single(Rig.Written(Branched, last)).Message)).Whole(seq => rig.Store.Get(seq)!.Message).Copy!;
        Assert.Contains(copy.Entries, e => e.Kind == Entry.Summary && e.Text.StartsWith("Summary "));
        Assert.Equal(table.Sessions[last].Entries.Where(e => e.Kind != Entry.Instructions).Take(copy.Entries.Count), copy.Entries);
    }

    // Files of 24,000 and few words, so nothing is ever too full. What counts is how much of the past every question reads again.
    [Fact]
    public async Task One_asked_on_over_many_files_reads_the_newest_again_and_finds_every_other_one_whole_in_its_folder()
    {
        const int Times = 12, File = 24_000;
        await using var rig = await Open();
        // The first is longer than the record holds, so its whole is one of Daoris's own files. The one of every third question was read before.
        static string Plan(int n) => $"Plan {n % 9}: " + new string('x', n == 0 ? 20_000 : 2_000) + $" and that is all of {n % 9}.";
        static string Note(int n) => JsonSerializer.Serialize(new { content = $"笔记 {n}: " + new string('n', 8_000), file_path = $"note-{n}.md" });
        void Works(int n)
        {
            var run = reviewer.Starts.Last().Run;
            foreach (var (act, of, input, result, tokens) in new[] { (new ActId(run, 1, "plan"), ActClass.Read, $"plan-{n % 9}.md", Plan(n), File), (new(run, 1, "note"), ActClass.Write, Note(n), "written", 3) })
            {
                reviewer.Current.Report(new Report.ActProposed(act, of, null, input));
                reviewer.Current.Report(new Report.ActDone(act, result, tokens));
            }
            reviewer.Current.Text($"Notes {n}.", 2_000);
            Says(reviewer, $"Answer {n}.");
        }
        var (id, last) = await Asked(rig);
        await rig.Files.CreateFolderAsync(FilePath.Parse(reviewer.Starts.Last().Folder));
        Works(0);
        for (var n = 1; n <= Times; n++)
        {
            Assert.EndsWith($"\nAnswer {n - 1}.", (await rig.Input(id, n + 1, builder)).Text);
            var before = rig.Record()[^1].Seq;
            Asks(builder, new { text = $"Question {n}?", session = last }, n + 1);
            last = await Colleague(rig, id, before);
            Works(n);
            await rig.Until(Rig.Became(last, SessionState.Done));
        }

        var asked = rig.Record().Where(m => Asking(m, id)).Select(m => m.Message.Subject).ToHashSet();
        var runs = rig.Record().Where(m => m.Message.Kind == RunOpened && asked.Contains(m.Message.Subject)).Select(m => (SessionFact.RunOpened)SessionFact.Read(m.Message)).ToArray();
        var figures = $"{runs.Count(r => r.Summary is not null)} summaries, {runs.Length} runs of work opened with {runs.Sum(r => r.Fill)}, the largest with {runs.Max(r => r.Fill)}";
        output.WriteLine(figures);
        Assert.True(runs.Max(r => r.Fill) < 2 * File + Times * 2_500, figures);

        // Whoever opens the last one's folder where its window says so has every plan and every note as it was.
        var start = reviewer.Starts.Last();
        async Task<string> Whole(string text) => Encoding.UTF8.GetString((await rig.Files.ReadAsync(
            FilePath.Parse(start.Folder) / Regex.Match(text, $@"{Regex.Escape(KeptFile.Placed)}/[\w./-]+\w").Value))!);
        var plans = start.Window.Where(e => e.Call?.Class == ActClass.Read).ToArray();
        var notes = start.Window.Where(e => e.Call?.Class == ActClass.Write).ToArray();
        Assert.Equal((Times, Times), (plans.Length, notes.Length));
        Assert.Equal(Plan(Times - 1), plans[^1].Text);
        for (var n = 0; n < Times - 1; n++)
        {
            Assert.True(plans[n].Text.Length < 300 && Plan(n).StartsWith(plans[n].Text), plans[n].Text);
            Assert.Equal(Plan(n), await Whole(Window.Text(plans[n])));
            Assert.Equal(Note(n), notes[n].Call!.Whole is null ? notes[n].Call!.Input : await Whole(Window.Text(notes[n])));
        }
        // Where the text of a written file is cut, the call still says which file it was.
        var written = JsonDocument.Parse(notes[0].Call!.Input).RootElement;
        Assert.Equal("note-0.md", written.GetProperty("file_path").GetString());
        Assert.StartsWith("笔记 0: ", written.GetProperty("content").GetString());
        Assert.True(notes[0].Call!.Input.Length < 400, notes[0].Call!.Input);
        Assert.Equal(Enumerable.Range(1, Times - 1).Select(n => $"Question {n}?"), start.Window.Where(e => e.Kind == Entry.Message).Select(e => e.Text));
    }

    [Fact]
    public async Task An_asker_that_stops_ends_the_colleague_it_brought_in()
    {
        await using var rig = await Open();
        var (id, colleague) = await Asked(rig);
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        await rig.Until(Rig.Became(colleague, SessionState.Failed));
    }
}
