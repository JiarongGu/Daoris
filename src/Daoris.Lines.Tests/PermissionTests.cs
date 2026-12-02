using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Lines.Tests;

/// <summary>A builder's permission asks go through Work's judge: what the policy passes is allowed, a role's holder answers a role's, the
/// owner answers the owner's, and a question nobody answers by its deadline is a denial with its reason.</summary>
[Trait("Category", "Process")]
public class PermissionTests
{

    /// <summary>A line whose builder is quiet, and the callback its builder's start was given.</summary>
    static async Task<(LineId Line, string Copy, Func<PermissionAsk, Task<PermissionVerdict>> Ask)> Open(World world)
    {
        var line = await world.Start("Look", "just look");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        var copy = world.Facts(line).OfType<Started>().Single().CopyPath;
        var request = world.Spy.Started.First(r => r.WorkingDirectory == copy);
        return (line, copy, ask => request.AskPermission(ask, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(60)));
    }

    /// <summary>The question whose evidence (what the builder asked to run, as the owner's card shows it) holds the words.</summary>
    static async Task<Row> QuestionAbout(World world, string words)
    {
        var seen = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "evidence" && r.Title.Authored?.Contains(words) == true);
        return await World.RowWhere(world.WorkRows("question"), r => r.Id == "question/" + seen.Id["evidence/".Length..]);
    }

    static async Task Propose(World world, params RiskRow[] rows)
    {
        var proposal = await world.Work.ProposeAsync(rows, World.Bound);
        await world.Work.AcceptAsync(proposal.Id, proposal.Digest, world.Actors.Owner, World.Bound);
    }

    static void Cast(World world, string rows) => File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"), "{\"vacancyHours\":0,\"roles\":[" + rows + "]}");

    [Fact]
    public async Task A_write_inside_the_lines_copy_is_allowed_for_the_run_and_asks_nobody()
    {
        using var world = new World();
        var (line, copy, ask) = await Open(world);
        var opened = world.Facts(line).OfType<PartOpened>().Single();   // no cast row names a mode: none is set, and the part keeps the one its agent reported
        Assert.Equal((RunMode.Own, false, "own", "auto"), (world.Spy.Started.First(r => r.WorkingDirectory == copy).Mode, File.Exists(Path.Combine(world.StubHome, "mode")), opened.Access, opened.Mode));

        var relative = await ask(new PermissionAsk("Write", """{"file_path":"notes.txt","content":"x"}"""));
        var absolute = await ask(new PermissionAsk("Edit", $$"""{"file_path":{{System.Text.Json.JsonSerializer.Serialize(Path.Combine(copy, "sub", "a.txt"))}}}"""));

        Assert.DoesNotContain(VerdictKind.Deny, new[] { relative.Kind, absolute.Kind });
    }

    [Theory]
    [InlineData("Bash", """{"command":"git push --force origin main"}""")]
    [InlineData("Bash", """{"command":"git reset --hard origin/main"}""")]
    [InlineData("Bash", """{"command":"rm -rf /outside/place"}""")]
    public async Task What_the_policy_makes_the_owners_is_asked_of_the_owner_the_line_needs_them_and_their_answer_goes_back_to_the_builder(string tool, string detail)
    {
        using var world = new World();
        var (line, _, ask) = await Open(world);

        var asking = ask(new PermissionAsk(tool, detail));
        var question = await QuestionAbout(world, detail);
        Assert.Equal(RowState.NeedsYou, question.State);
        Assert.Equal((true, false), (question.Title.Words!.Key.StartsWith("work.kind.", StringComparison.Ordinal), System.Text.Json.JsonSerializer.Serialize(question).Contains("YES")));   // the owner's card speaks the policy's words; YES and NO are the holder's
        await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.State == RowState.NeedsYou);
        Assert.False(asking.IsCompleted);

        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Refused, "not this one", world.Actors.Owner, World.Bound);
        var denied = await asking;
        Assert.Equal((VerdictKind.Deny, true), (denied.Kind, denied.Reason!.Contains("not this one")));
        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "permission");
        Assert.Equal(("lines.call.answered.bare", "outcome.refused"), (call.Detail!.Words!.Key, call.Detail.Words.Parts!["outcome"].Key));   // the owner's press is said by its outcome alone
        Assert.All(new[] { detail[12..^2], @"\\outside" }, never => Assert.DoesNotContain(never, System.Text.Json.JsonSerializer.Serialize(call)));   // its kind and its places, never the raw arguments nor a machine path
    }

    [Fact]
    public async Task The_owners_yes_allows_the_ask_once_their_always_lets_the_same_ask_pass_at_once_with_nobody_asked_and_the_card_shows_what_was_asked_to_run_whole_the_copy_relative_and_the_home_as_a_tilde()
    {
        using var world = new World();
        var (_, copy, ask) = await Open(world);
        string Input(string at, string home) => System.Text.Json.JsonSerializer.Serialize(new { command = $"git push --force origin main {new string('x', 5000)} {at}build {home}notes" });

        var asking = ask(new PermissionAsk("Bash", Input(copy + Path.DirectorySeparatorChar, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + Path.DirectorySeparatorChar)));
        var question = await QuestionAbout(world, "git push --force");
        Assert.Equal("Bash " + Input("", "~" + Path.DirectorySeparatorChar), (await World.RowWhere(world.WorkRows("question"), r => r.Id == "evidence/" + question.Id["question/".Length..])).Title.Authored);   // as written, but the copy relative and the home `~`: the one exception 09-rows.md makes, rows never leaving the desktop
        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Pass, "go on", world.Actors.Owner, World.Bound);
        Assert.Equal(VerdictKind.AllowOnce, (await asking).Kind);

        var again = ask(new PermissionAsk("Bash", """{"command":"git push --force origin work"}"""));   // once is once: the next asks again
        var card = await QuestionAbout(world, "origin work");
        var always = card.Acts.Single(a => a.Verb == "always-machine");   // the home places this repository at the machine: no repository or room of its own
        Assert.Equal(("git push", "role.build"), (always.Label.Args!["match"], always.Label.Parts!["role"].Key));   // what it allows, shown before the press
        Assert.Null((await world.WorkRows("question").PressAsync(new Press(card.Id, always.Verb, null, card.Version, world.Actors.Owner), World.Bound)).Refusal);
        Assert.Equal(VerdictKind.AllowOnce, (await again).Kind);
        Assert.Equal(VerdictKind.AllowOnce, (await ask(new PermissionAsk("Bash", """{"command":"git push --force origin other"}"""))).Kind);   // no card: the rule passed it
        await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "allowed" && r.Title.Words!.Args!["count"] == "1");
    }

    [Theory]
    [InlineData("YES", VerdictKind.AllowOnce)]
    [InlineData("NO", VerdictKind.Deny)]
    public async Task What_the_policy_gives_a_role_and_an_ask_the_table_cannot_class_are_asked_of_the_roles_holder_never_the_owner_and_the_builder_waits_for_its_answer(string said, VerdictKind expected)
    {
        using var world = new World();
        Cast(world, """{"role":"reviewer","place":"machine","agent":"stub","account":"any"},{"role":"permissions","place":"machine","agent":"stub","account":"any"}""");
        await Propose(world, new RiskRow("remote.push", "machine", "role", "reviewer"));
        var (_, _, ask) = await Open(world);

        var verdict = await ask(new PermissionAsk("Bash", $$"""{"command":"git push origin work stub:say {{said}}"}"""));

        Assert.Equal(expected, verdict.Kind);
        // The rail's Calls card: the ask with the judge's verdict (the role it gave the ask to) and who settled it, the holder's own actor.
        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "permission");
        var words = call.Title.Words!;
        Assert.Equal(("work.kind.remote.push", "lines.verdict.role", "reviewer"), (words.Parts!["kind"].Key, words.Parts["verdict"].Key, words.Parts["verdict"].Parts!["role"].Args!["role"]));
        Assert.Equal(("actor.holder", expected == VerdictKind.AllowOnce ? "outcome.pass" : "outcome.red"), (call.Detail!.Words!.Parts!["by"].Key, call.Detail.Words.Parts["outcome"].Key));
        Assert.Equal(expected == VerdictKind.AllowOnce ? RowState.Done : RowState.Failed, call.State);
        Assert.StartsWith("request/", Assert.Single(call.Children));   // the request its question opened stands under it

        Assert.Equal(expected, (await ask(new PermissionAsk("Teleport", $$"""{"to":"stub:say {{said}}"}"""))).Kind);   // unclassed: the permissions holder's
        Assert.NotEqual(RowState.NeedsYou, (await QuestionAbout(world, "Teleport")).State);   // a role's question never needed the owner
    }

    [Fact]
    public async Task An_ask_the_policy_allows_writes_no_fact_and_is_counted_on_one_row_of_its_kind()
    {
        using var world = new World();
        var (line, _, ask) = await Open(world);

        for (var i = 0; i < 3; i++) Assert.Equal(VerdictKind.AllowOnce, (await ask(new PermissionAsk("Bash", """{"command":"git push origin work"}"""))).Kind);   // the seed passes a push

        var counted = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "allowed" && r.Title.Words!.Args!["count"] == "3");
        Assert.Equal(("work.kind.remote.push", 0), (counted.Title.Words!.Parts!["kind"].Key, world.Facts(line).OfType<Called>().Count()));
    }

    [Theory]
    [InlineData("stub", "stub-large")]
    [InlineData("codex-acp", null)]   // a cast row for another agent gives the builder no model of its own
    public async Task The_builders_start_carries_the_model_and_effort_casting_gives_its_role_and_the_tier_that_ran_is_said(string agent, string? model)
    {
        using var world = new World();
        Cast(world, $$"""{"role":"build","place":"machine","agent":"{{agent}}","account":"any","model":"{{model ?? "gpt-9"}}","effort":"high"}""");

        var line = await world.Start("Look", "just look");

        var request = world.Spy.Started.First(r => r.WorkingDirectory == world.Facts(line).OfType<Started>().Single().CopyPath);
        Assert.Equal((model, model is null ? null : "high"), (request.Model, request.Effort));
        if (model is not null) await world.Until(line, f => f.OfType<PartTier>().Any(t => t.Ran == model), "the tier that ran");
    }

    [Theory]
    [InlineData("YES", "YES: ")]
    [InlineData("NO", "NO: ")]
    public async Task The_builders_ask_reaches_the_roles_holder_through_Work_and_its_answer_comes_back_as_words(string said, string expected)
    {
        using var world = new World();
        Cast(world, """{"role":"reviewer","place":"machine","agent":"stub","account":"any"}""");
        await Open(world);

        var ask = world.Spy.Started.Last().Tools.Single(t => t.Name == "ask");
        Assert.Equal(["role", "words"], ask.Fields);   // no line, session or sender: the tool is served on this line's connection
        var answer = await ask.Handler(new Dictionary<string, string> { ["role"] = "reviewer", ["words"] = $"is it sound? stub:say {said} fine" }, World.Bound).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal((true, true), (answer.StartsWith(expected, StringComparison.Ordinal), answer.Contains("fine")));
        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "tool");   // the tool served, with its answer, on the rail's Calls card
        Assert.Equal(("lines.call.tool", "ask", "actor.holder"), (call.Title.Words!.Key, call.Title.Words.Args!["tool"], call.Detail!.Words!.Parts!["by"].Key));
        Assert.Equal((said == "YES" ? "outcome.pass" : "outcome.red", "lines.call.answered"), (call.Detail.Words.Parts["outcome"].Key, call.Detail.Words.Key));
        Assert.Contains("fine", call.Detail.Words.Args!["words"]);   // the holder's own words
        Assert.StartsWith("request/", Assert.Single(call.Children));
    }

    [Fact]
    public async Task The_builders_ask_of_the_panel_is_one_call_with_its_rounds_requests_under_it_with_no_panel_cast_nothing_is_asked_and_an_ask_given_up_is_withdrawn()
    {
        using var world = new World();
        var (line, _, _) = await Open(world);
        var ask = world.Spy.Started.Last().Tools.Single(t => t.Name == "ask");
        using var cancel = new CancellationTokenSource();
        var given = ask.Handler(new Dictionary<string, string> { ["role"] = "reviewer", ["words"] = "Is it sound?" }, cancel.Token);   // nobody holds the reviewer: vacant
        var question = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question");
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => given);
        Assert.Equal(RowState.Off, (await World.RowWhere(world.WorkRows("question"), r => r.Id == question.Id && r.State != RowState.Waiting)).State);   // withdrawn: nobody answers it
        Task<string> Panel() => ask.Handler(new Dictionary<string, string> { ["role"] = "panel", ["words"] = """How to key it? stub:say YES [{"idea":"by tree","reason":"r","effort":"small","risk":"low","reversible":true}]""" }, World.Bound).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Contains("no panel is cast here", await Panel());
        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Detail?.Words?.Key == "lines.call.refused.no-panel")).State);
        Cast(world, """{"role":"panel","place":"machine","agent":"stub","account":"any"},{"role":"supervisor","place":"machine","agent":"stub","account":"any"}""");

        Assert.Contains("1 of 1", await Panel());

        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Children.Count == 2);   // the panel holder's request, then the synthesis's
        Assert.Equal(("lines.call.tool", "ask"), (call.Title.Words!.Key, call.Title.Words.Args!["tool"]));
        Assert.DoesNotContain("answered", world.Facts(line).OfType<Called>().Last().Words);   // the synthesiser's own words; the count is Daoris's, said to the builder alone
    }

    [Fact]
    public async Task The_builders_quest_for_another_repository_the_home_knows_is_judged_as_publishing_and_on_its_yes_is_a_lane_of_the_lines_ask_taken_for_its_line_at_once()
    {
        using var world = new World();
        Cast(world, """{"role":"supervisor","place":"machine","agent":"stub","account":"any"}""");
        var (line, _, _) = await Open(world);
        var quest = world.Spy.Started.Last().Tools.Single(t => t.Name == "quest");
        Task<string> Publish(string repo, string brief, string title = "Docs") => quest.Handler(new Dictionary<string, string> { ["repository"] = repo, ["title"] = title, ["brief"] = brief }, World.Bound).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Contains("not a repository this home knows", await Publish("nowhere", "x"));
        Assert.Contains("this line's own", await Publish(World.Id.Value, "x"));
        Assert.Contains("already a quest", await Publish("other", "x", "Look"));   // the line's own quest's title, checked before anyone is asked
        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Detail?.Words?.Key == "lines.call.refused.title")).State);
        Assert.Contains("not published: Red", await Publish("other", "write the docs\nstub:say NO not there"));   // the seed puts it to the supervisor
        var late = Publish("other", "write the docs\nstub:hold");
        await QuestionAbout(world, "stub:hold");
        world.Clock.Now += TimeSpan.FromMinutes(11);
        Assert.Contains("not published: TimedOut", await late);
        Assert.Empty(world.Linked);
        var said = await Publish("other", "write the docs\nstub:say YES go");

        Assert.Equal(said, await Publish("other", "asked again"));   // the same quest asked again is the one there is, and nobody is asked
        var published = world.Linked[0].Quest;
        Assert.Equal([(published.Value, "other"), (published.Value, "other")], world.Linked.Select(l => (l.Quest.Value, l.Repo.Value)));
        Assert.Contains($"quest/{line.Value}", (await World.RowWhere(world.WorkRows("ask"), r => r.Children.Contains($"quest/{published.Value}"))).Children);
        var row = await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{published.Value}");
        Assert.Equal(RowState.Working, row.State);   // taken for the lines as it is published: a host that ends before its line starts starts it at the next
        Assert.Contains("a file is added", row.Detail!.Authored);   // the ask's requirements ride its brief
    }

    [Fact]
    public async Task A_part_is_minted_as_a_builder_actor_of_its_line_ends_with_it_and_its_say_is_its_own_question_whose_answer_reaches_the_builder_across_a_restart_and_the_lines_end_withdraws()
    {
        using var world = new World();
        var (line, copy, _) = await Open(world);

        var opened = world.Facts(line).OfType<PartOpened>().Single();
        var builder = world.Actors.Get(opened.Actor!)!;
        Assert.Equal((ActorKind.Agent, "build", line.Value, true, false), (builder.Kind, builder.Role, builder.Line, builder.Ended is null, world.Actors.SameFamily(builder, world.Actors.Owner)));   // the part runs on
        var say = world.Spy.Started.Last().Tools.Single(t => t.Name == "say");
        Assert.Equal(("words", "told"), (string.Join(",", say.Fields), await say.Handler(new Dictionary<string, string> { ["words"] = $"stuck at {Path.Combine(copy, "src")}" }, World.Bound)));   // nobody holds the role: it waits for its exit
        Assert.Equal(("stuck at src", "lines.call.told"), (world.Facts(line).OfType<Called>().Single().Asked, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call")).Detail!.Words!.Key));   // as rows show it; a key, never the English the agent reads

        world.Reopen();   // the host ends before the answer comes, and the owner answers it at its exit
        world.Supervision.Answer(Outcome.Refused, "not yet", world.Actors.Owner.Id);
        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == LineState.HeardKey("owner", "q0") && s.Words.Contains("wait for")) && world.Supervision.Took.Contains("q0"),
            "the owner's no told to the builder as its card says a no does, then taken");
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the restarted part");
        Assert.Equal("told", await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "one more" }, World.Bound));
        await world.Lines.StopAsync(line, "done", World.Bound);
        await world.Until(line, _ => world.Supervision.Took.Contains("q1"), "the open say withdrawn by the line's end");
        await world.Until(line, f => f.OfType<PartEnded>().Count() == 2, "the part ended");
        Assert.NotNull(world.Actors.Get(world.Facts(line).OfType<PartOpened>().Last().Actor!)!.Ended);
    }

    [Fact]
    public async Task With_no_permissions_holder_cast_an_unclassed_ask_walks_up_to_the_final_exit_and_is_denied_at_its_deadline()
    {
        using var world = new World();
        Cast(world, """{"role":"reviewer","place":"machine","agent":"stub","account":"any"}""");
        var (_, _, ask) = await Open(world);

        var asking = ask(new PermissionAsk("Teleport", """{"to":"elsewhere"}"""));
        var exit = await QuestionAbout(world, "Teleport");
        world.Clock.Now += TimeSpan.FromHours(2);

        Assert.Equal(RowState.NeedsYou, exit.State);   // the exit's notice is the owner's to see
        var verdict = await asking;
        Assert.Equal(VerdictKind.Deny, verdict.Kind);
        Assert.Contains("deadline", verdict.Reason);   // nobody answered by its deadline, and it is said
    }

    [Fact]
    public async Task A_full_builder_starts_in_the_agents_no_ask_mode_and_no_ask_is_raised_or_judged_and_a_harness_with_no_such_mode_refuses_a_full_start_with_its_reason()
    {
        using var world = new World();
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => world.Fleet.StartAsync(
            new StartRequest(AgentId.OpenAiCompatible, null, world.Scratch.Sub("x"), "hi", null, null, null, [], (_, _) => Task.FromResult(PermissionVerdict.AllowOnce), RunMode.Full), World.Bound));
        Assert.Contains("no-ask mode", refused.Message);
        Cast(world, """{"role":"build","place":"machine","agent":"stub","account":"any","mode":"full"}""");
        var line = await world.Start("Ask", "stub:allowkeys");

        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the turn's end");

        Assert.Equal(RunMode.Full, world.Spy.Started.First(r => r.Prompt.Contains("stub:allowkeys")).Mode);
        Assert.Equal("bypassPermissions", File.ReadAllText(Path.Combine(world.StubHome, "mode")));
        Assert.Contains("answers: auto auto auto", world.Facts(line).OfType<TurnEnded>().First().Last);
        var questions = new List<Row>();
        try
        {
            await foreach (var change in world.WorkRows("question").Watch(new CancellationTokenSource(TimeSpan.FromMilliseconds(500)).Token))
                if (change is Upserted u) questions.Add(u.Row);
        }
        catch (OperationCanceledException) { }
        Assert.Empty(questions);
    }

    [Fact]
    public async Task A_builder_cast_to_ask_runs_in_the_harness_ask_mode_its_ask_reaches_the_judge_and_the_mode_it_reports_is_kept_as_it_moves()
    {
        using var world = new World();
        Cast(world, """{"role":"build","place":"machine","agent":"stub","account":"any","mode":"ask"}""");

        var line = await world.Start("Ask", "stub:mode bypassPermissions\nstub:allowkeys");
        var question = await QuestionAbout(world, "Write");   // the stub's ask names no place: unclassed, the permissions role's; nobody holds it here, so it is the final exit

        Assert.Equal(RowState.NeedsYou, question.State);
        Assert.Equal(RunMode.Ask, world.Spy.Started.First(r => r.Prompt.Contains("stub:allowkeys")).Mode);
        Assert.Equal("default", File.ReadAllText(Path.Combine(world.StubHome, "mode")));   // the harness's own ask mode, set before the prompt
        await world.Until(line, f => f.OfType<PartMode>().Any(), "the mode the agent reported next");   // what it reported once open, kept by what its asks come to, then later
        var opened = world.Facts(line).OfType<PartOpened>().Single();
        Assert.Equal((("asks", "default"), new PartMode(1, "full", "bypassPermissions", false)), ((opened.Access, opened.Mode), world.Facts(line).OfType<PartMode>().Single()));
    }
}
