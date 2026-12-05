using Daoris.Access;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Lines.Tests;

/// <summary>A builder's permission asks go through Work's one ruler: what a rule allows is allowed, a role's holder answers what a rule gives a role, the
/// root answers root's, and a question nobody answers by its deadline is a denial with its reason.</summary>
[Trait("Category", "Process")]
public class PermissionTests
{

    /// <summary>A line whose builder is quiet, and the callback its builder's start was given.</summary>
    static async Task<(SessionId Line, string Copy, Func<PermissionAsk, Task<PermissionVerdict>> Ask)> Open(World world)
    {
        var line = await world.Start("Look", "just look");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        var copy = world.Facts(line).OfType<Started>().Single().CopyPath;
        var request = world.Spy.Started.First(r => r.WorkingDirectory == copy);
        return (line, copy, ask => request.AskPermission(ask, CancellationToken.None).WaitAsync(World.Patience));
    }

    /// <summary>The question whose evidence (what the builder asked to run, as root's card shows it) holds the words.</summary>
    static async Task<Row> QuestionAbout(World world, string words)
    {
        var seen = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "evidence" && r.Title.Authored?.Contains(words) == true);
        return await World.RowWhere(world.WorkRows("question"), r => r.Id == "question/" + seen.Id["evidence/".Length..]);
    }

    static void Cast(World world, string rows) => File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"), "{\"vacancyHours\":0,\"roles\":[" + rows + "]}");

    [Fact]
    public async Task A_role_outside_any_line_is_ruled_by_the_same_rules_a_rule_for_it_answers_and_none_puts_the_ask_to_root_whose_always_writes_that_rule()
    {
        using var world = new World();
        var actor = world.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Agent: "stub"));
        Task<PermissionVerdict> Ask(Actor by, string command) => RoleAsk.PermitAsync(world.Work, TimeSpan.FromMinutes(1), _ => (null, null), world.Scratch.Path, "stub",
            new PermissionAsk("Bash", $$"""{"command":"{{command}}"}"""), by, CancellationToken.None).WaitAsync(World.Patience);

        var asking = Ask(actor, "rm build/tmp.txt");   // no rule is for her: root's question, with the one's always
        var card = await QuestionAbout(world, "rm build/tmp.txt");
        Assert.Equal("always-machine", card.Form!.Send.Verb);
        Assert.Null((await world.WorkRows("question").PressAsync(new Press(card.Id, card.Form.Send.Verb, null, card.Version, world.Actors.Root), World.Bound)).Refusal);
        Assert.Equal(VerdictKind.AllowOnce, (await asking).Kind);

        Assert.Equal(VerdictKind.AllowOnce, (await Ask(actor, "rm build/tmp.txt")).Kind);   // her rule answers, nobody asked
        var other = Ask(world.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder", Agent: "stub")), "rm build/tmp.txt");   // a rule for one role is not another's
        await world.Work.AnswerAsync(new QuestionId((await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou)).Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        Assert.Equal(VerdictKind.Deny, (await other).Kind);
    }

    [Fact]
    public async Task A_harness_ask_of_a_role_outside_a_session_is_decided_at_the_repository_holding_every_place_it_names_and_one_naming_none_or_two_at_the_machine()
    {
        using var world = new World();
        var (a, b) = (Directory.CreateDirectory(world.Scratch.Sub("repo-a")).FullName, Directory.CreateDirectory(world.Scratch.Sub("repo-b")).FullName);
        var actor = world.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Agent: "stub"));
        await world.Work.Access.SetAsync(new Rule("assistant", "run", "Edit {repo}/**", "machine/repo-a", null, Effect.Allow, null, default, ""), world.Actors.Root, CancellationToken.None);
        Task<PermissionVerdict> Ask(string tool, string detail) => RoleAsk.PermitAsync(world.Work, TimeSpan.FromMinutes(1), RoleAsk.At(new Dictionary<string, string> { ["repo-a"] = a, ["repo-b"] = b }),
            world.Scratch.Path, "stub", new PermissionAsk(tool, detail), actor, CancellationToken.None);
        static string Edit(params string[] files) => System.Text.Json.JsonSerializer.Serialize(new { file_path = files[0], paths = files[1..] });

        Assert.Equal(VerdictKind.AllowOnce, (await Ask("Edit", Edit(Path.Combine(a, "x.txt"))).WaitAsync(World.Patience)).Kind);   // her rule at that repository's place allows it: nobody was asked
        foreach (var (detail, always) in new[] { (Edit(Path.Combine(b, "y.txt")), "always-repository"), (Edit(Path.Combine(a, "x.txt"), Path.Combine(b, "y.txt")), "always-machine"), ("""{"file_path":"x.txt"}""", "always-machine") })   // another repository (its own place), two, and none (the machine)
        {
            var asking = Ask("Edit", detail);
            var card = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou);
            Assert.Equal(always, card.Form!.Send.Verb);   // the question's place: what its always offers first
            await world.Work.AnswerAsync(new QuestionId(card.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
            Assert.Equal(VerdictKind.Deny, (await asking.WaitAsync(World.Patience)).Kind);
        }
    }

    [Fact]
    public async Task An_ask_with_no_tool_name_goes_to_root_headed_by_its_title_which_is_for_display_and_never_names_a_tool_a_rule_matches()
    {
        using var world = new World();
        var (_, _, ask) = await Open(world);
        var asking = ask(new PermissionAsk("", """{"changes":"x"}""", "Edit notes.txt"));
        var question = await QuestionAbout(world, "changes: x");
        var well = await World.RowWhere(world.WorkRows("question"), r => r.Id == "evidence/" + question.Id["question/".Length..]);
        Assert.StartsWith("?\ntitle: Edit notes.txt\n", well.Title.Authored);   // the tool stays `?` as judged; the title is the agent's own line
        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        Assert.Equal(VerdictKind.Deny, (await asking).Kind);
        Assert.Equal("?", (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "permission")).Title.Words!.Args!["tool"]);   // never the title, which anyone may write
    }

    [Fact]
    public async Task A_write_inside_the_lines_copy_passes_by_the_seed_rules_with_nobody_asked_writing_no_fact_counted_on_one_row_of_its_tool()
    {
        using var world = new World();
        var (line, copy, ask) = await Open(world);
        var opened = world.Facts(line).OfType<PartOpened>().Single();   // no cast row names a mode: none is set, and the part keeps the one its agent reported
        Assert.Equal((RunMode.Own, false, "own", "auto"), (world.Spy.Started.First(r => r.WorkingDirectory == copy).Mode, File.Exists(Path.Combine(world.StubHome, "mode")), opened.Access, opened.Mode));

        var place = System.Text.Json.JsonSerializer.Serialize(new { file_path = Path.Combine(copy, "sub", "a.txt"), content = "x" });
        for (var i = 0; i < 3; i++) Assert.Equal(VerdictKind.AllowOnce, (await ask(new PermissionAsk("Write", place))).Kind);
        foreach (var served in new[] { "ask", "ask_part", "say", "git_status", "git_diff", "git_log", "run_check", "commit", "run_script" })   // a builder's own served tools, which an ask mode asks about, are seeded
            Assert.Equal(VerdictKind.AllowOnce, (await ask(new PermissionAsk("mcp__daoris__" + served, """{"title":"t"}"""))).Kind);

        var counted = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "allowed" && r.Title.Words!.Args!["count"] == "3");
        Assert.Equal(("Write", 0), (counted.Title.Words!.Args!["tool"], world.Facts(line).OfType<Called>().Count()));
    }

    [Fact]
    public async Task A_helpers_ask_is_put_to_root_as_the_sessions_would_be_and_its_record_names_the_opener()
    {
        using var world = new World();
        var (line, _, ask) = await Open(world);
        var asking = ask(new PermissionAsk("Bash", """{"command":"git push --force origin main"}""", Opener: "task1"));
        var question = await QuestionAbout(world, "git push --force origin main");   // the same question, the same card
        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        Assert.Equal(VerdictKind.Deny, (await asking).Kind);
        Assert.Equal("task1", world.Facts(line).OfType<Called>().Single(c => c.Verdict == "root").Opener);
    }

    [Fact]
    public async Task A_compound_script_in_a_login_shell_is_judged_part_by_part_so_an_allow_of_its_first_part_does_not_pass_the_second()
    {
        using var world = new World();
        await world.Work.Access.SetAsync(new Rule("builder", Call.Run, "npm test *", "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, World.Bound);
        var (_, _, ask) = await Open(world);
        Assert.Equal(VerdictKind.AllowOnce, (await ask(new PermissionAsk("exec_command", """{"command":["bash","-lc","npm test a"]}"""))).Kind);
        var asking = ask(new PermissionAsk("exec_command", """{"command":["bash","-lc","npm test a && rm -rf /"]}"""));
        var question = await QuestionAbout(world, "rm -rf /");
        Assert.False(asking.IsCompleted);
        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        Assert.Equal(VerdictKind.Deny, (await asking).Kind);
    }

    [Theory]
    [InlineData("Bash", """{"command":"git push --force origin main"}""")]
    [InlineData("Bash", """{"command":"git reset --hard origin/main"}""")]
    [InlineData("Bash", """{"command":"rm -rf /outside/place"}""")]
    [InlineData("Bash", """{"command":"git diff a.txt ../outside"}""")]   // the seeds allow no shell: git falls back to reading beyond the copy
    [InlineData("PowerShell", """{"command":"git log -1 '--format=tformat:a b\" --output=../x \"HEAD'"}""")]
    [InlineData("Bash", """{"command":"ls 'u?\\*'"}""")]
    [InlineData("Glob", """{"pattern":"C:/elsewhere/.ssh/*"}""")]   // nor a search naming no place in the copy
    public async Task What_no_rule_matches_is_asked_of_root_the_line_needs_them_and_their_answer_goes_back_to_the_builder(string tool, string detail)
    {
        using var world = new World();
        var (line, _, ask) = await Open(world);

        var asking = ask(new PermissionAsk(tool, detail));
        var question = await QuestionAbout(world, System.Text.Json.Nodes.JsonNode.Parse(detail)!.AsObject().Single().Value!.GetValue<string>());   // its argument as written, never escaped
        Assert.Equal(RowState.NeedsYou, question.State);
        Assert.Equal((true, false), (question.Title.Words!.Key.StartsWith("work.headline.", StringComparison.Ordinal), System.Text.Json.JsonSerializer.Serialize(question).Contains("YES")));   // root's card speaks the policy's words; YES and NO are the holder's
        await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.State == RowState.NeedsYou);
        Assert.False(asking.IsCompleted);

        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Refused, "not this one", world.Actors.Root, World.Bound);
        var denied = await asking;
        Assert.Equal((VerdictKind.Deny, true), (denied.Kind, denied.Reason!.Contains("not this one")));
        var grant = world.Facts(line).OfType<Requested>().Single(r => r.Topic == "grant");
        Assert.Equal((Outcome.Refused, grant.Question), (Assert.Single(world.Facts(line).OfType<Replied>()).Outcome, Assert.Single(world.Facts(line).OfType<Replied>()).Question));   // the line heard root's no on the question its own fact names
        Assert.Equal(world.Actors.Root.Id, world.Facts(line).OfType<Called>().Single(c => c.Verdict == "root").By);   // and who said it
        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "permission");
        Assert.Equal(("lines.call.answered.bare", "outcome.refused"), (call.Detail!.Words!.Key, call.Detail.Words.Parts!["outcome"].Key));   // root's press is said by its outcome alone
        Assert.All(new[] { detail[12..^2], @"\\outside" }, never => Assert.DoesNotContain(never, System.Text.Json.JsonSerializer.Serialize(call)));   // its tool and its places, never the raw arguments nor a machine path
    }

    [Fact]
    public async Task The_roots_yes_allows_the_ask_once_their_always_keeps_the_exact_command_which_then_passes_with_nobody_asked_and_never_another_and_the_card_shows_what_was_asked_to_run_whole_the_copy_relative_and_the_home_as_a_tilde()
    {
        using var world = new World();
        var (_, copy, ask) = await Open(world);
        string Command(string at, string home) => $"git push --force origin main && echo 'done' {new string('x', 5000)} {at}build {home}notes";
        var input = System.Text.Json.JsonSerializer.Serialize(new { command = Command(copy + Path.DirectorySeparatorChar, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + Path.DirectorySeparatorChar), description = "Push \"it\"" });

        var asking = ask(new PermissionAsk("Bash", input));
        var question = await QuestionAbout(world, "git push --force");
        // The tool, then its command decoded as written and each other argument by name: as written, but the copy relative and the home `~` (the one exception
        // 09-rows.md makes, rows never leaving the desktop)
        Assert.Equal($"Bash\n{Command("", "~" + Path.DirectorySeparatorChar)}\ndescription: Push \"it\"", (await World.RowWhere(world.WorkRows("question"), r => r.Id == "evidence/" + question.Id["question/".Length..])).Title.Authored);
        await world.Work.AnswerAsync(new QuestionId(question.Id["question/".Length..]), Outcome.Pass, "go on", world.Actors.Root, World.Bound);
        Assert.Equal(VerdictKind.AllowOnce, (await asking).Kind);

        var again = ask(new PermissionAsk("Bash", """{"command":"rm build/tmp.txt"}"""));   // once is once: the next asks again
        var card = await QuestionAbout(world, "rm build/tmp.txt");
        Assert.Equal(("rm build/tmp.txt", "always-repository"), (card.Form!.Initial, card.Form.Send.Verb));   // the exact command; the one place the repository sits at, Work's
        Assert.Null((await world.WorkRows("question").PressAsync(new Press(card.Id, "always-repository", null, card.Version, world.Actors.Root), World.Bound)).Refusal);
        Assert.Equal(VerdictKind.AllowOnce, (await again).Kind);
        Assert.Equal(VerdictKind.AllowOnce, (await ask(new PermissionAsk("Bash", """{"command":"rm build/tmp.txt"}"""))).Kind);   // no card: the rule passed it
        await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "allowed" && r.Title.Words!.Args!["count"] == "1");
        var home = ask(new PermissionAsk("Bash", """{"command":"rm -rf ~"}"""));   // never passed by it: nothing matches, so root answers
        var deleting = await QuestionAbout(world, "rm -rf ~");
        await world.Work.AnswerAsync(new QuestionId(deleting.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        Assert.Equal((RowState.NeedsYou, VerdictKind.Deny), (deleting.State, (await home).Kind));
    }

    [Fact]
    public async Task An_ask_answered_from_now_on_stands_in_the_sessions_calls_with_See_the_rule_which_opens_permissions_at_the_rule_it_made()
    {
        using var world = new World();
        var (_, _, ask) = await Open(world);
        var always = ask(new PermissionAsk("Bash", """{"command":"rm build/tmp.txt"}"""));
        var card = await QuestionAbout(world, "rm build/tmp.txt");
        Assert.Null((await world.WorkRows("question").PressAsync(new Press(card.Id, "always-repository", null, card.Version, world.Actors.Root), World.Bound)).Refusal);
        Assert.Equal(VerdictKind.AllowOnce, (await always).Kind);
        var made = Gate.IdOf(Assert.Single(world.Work.Access.Standing().Rules, r => r.Pattern == "rm build/tmp.txt"));

        var call = await World.RowWhere(world.Lines.Rows, r => r is { Kind: "call", Class: "permission" } && r.Children.Any(c => c.EndsWith("/rule", StringComparison.Ordinal)));
        var see = await World.RowWhere(world.Lines.Rows, r => r.Id == call.Children.Single(c => c.EndsWith("/rule", StringComparison.Ordinal)));
        Assert.Equal(("rule.see", "settings/risk", made), (see.Title.Words!.Key, see.Opens, see.Subject));   // *See the rule*: Permissions, opened at the rule the answer made
    }

    [Fact]
    public async Task See_the_rule_leaves_the_sessions_call_when_the_rule_it_made_is_removed()
    {
        using var world = new World();
        var (_, _, ask) = await Open(world);
        var always = ask(new PermissionAsk("Bash", """{"command":"rm build/tmp.txt"}"""));
        var card = await QuestionAbout(world, "rm build/tmp.txt");
        Assert.Null((await world.WorkRows("question").PressAsync(new Press(card.Id, "always-repository", null, card.Version, world.Actors.Root), World.Bound)).Refusal);
        Assert.Equal(VerdictKind.AllowOnce, (await always).Kind);
        await World.RowWhere(world.Lines.Rows, r => r is { Kind: "call", Class: "permission" } && r.Children.Any(c => c.EndsWith("/rule", StringComparison.Ordinal)));
        var made = Assert.Single(world.Work.Access.Standing().Rules, r => r.Pattern == "rm build/tmp.txt");

        await world.Work.Access.RemoveAsync(made.Role, made.Act, made.Pattern, made.Place, made.Paths, world.Actors.Root, World.Bound);

        await World.RowWhere(world.Lines.Rows, r => r is { Kind: "call", Class: "permission" } && !r.Children.Any(c => c.EndsWith("/rule", StringComparison.Ordinal)));   // a rule that no longer stands is linked to nowhere
    }

    [Fact]
    public async Task A_builders_ask_with_one_part_under_a_stricter_rule_reaches_root_offering_only_once_and_no_and_naming_it_while_one_with_every_part_unmatched_offers_the_lifetimes()
    {
        using var world = new World();
        await world.Work.Access.SetAsync(new Rule("builder", Call.Run, "git *", "machine", null, Effect.Ask, "supervisor", default, ""), world.Actors.Root, World.Bound);
        var (_, _, ask) = await Open(world);

        var covered = ask(new PermissionAsk("Bash", """{"command":"git status && npm test"}"""));   // one part a rule asks a role for, one nothing matches: root
        var card = await QuestionAbout(world, "git status");
        Assert.DoesNotContain(card.Acts.Select(a => a.Verb), v => v is "session" or "for-60" or "for-1440" or "always-machine");   // no allow would change the decision; a review by a cast role still would
        Assert.Equal("work.refused.verb", (await world.WorkRows("question").PressAsync(new Press(card.Id, "always-machine", null, card.Version, world.Actors.Root), World.Bound)).Refusal!.Key);
        await world.Work.AnswerAsync(new QuestionId(card.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        await covered;

        var free = ask(new PermissionAsk("Bash", """{"command":"npm test && npm run lint"}"""));
        var open = await QuestionAbout(world, "npm run lint");
        Assert.Contains("for-60", open.Acts.Select(a => a.Verb));
        await world.Work.AnswerAsync(new QuestionId(open.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        await free;
    }

    [Fact]
    public async Task Each_answer_a_card_may_offer_is_tried_as_it_would_be_written_so_one_a_same_key_ask_would_leave_unchanged_is_not_offered_and_one_that_would_replace_it_is()
    {
        using var world = new World();
        var (line, _, ask) = await Open(world);
        var place = world.Work.PlaceOf(new RepoId(world.Facts(line).OfType<Started>().Single().Repo));
        async Task<IReadOnlyList<string>> VerbsWith(string at, string command)
        {
            await world.Work.Access.SetAsync(new Rule("builder", Call.Run, command, at, null, Effect.Ask, "root", default, ""), world.Actors.Root, World.Bound);
            var asking = ask(new PermissionAsk("Bash", $$"""{"command":"{{command}}"}"""));
            var card = await QuestionAbout(world, command);
            await world.Work.AnswerAsync(new QuestionId(card.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
            await asking;
            return card.Acts.Select(a => a.Verb).ToList();
        }
        var atRepo = await VerbsWith(place, "rm build/tmp.txt");   // the ask sits where the repository's always would land: that answer replaces it
        Assert.Contains("always-repository", atRepo);
        Assert.All(new[] { "session", "for-60", "for-1440", "always-machine" }, hidden => Assert.DoesNotContain(hidden, atRepo));   // each changes nothing
        var atMachine = await VerbsWith("machine", "rm build/other.txt");   // here only the everywhere answer replaces it
        Assert.Contains("always-machine", atMachine);
        Assert.All(new[] { "always-repository", "for-60" }, hidden => Assert.DoesNotContain(hidden, atMachine));
    }

    [Theory]
    [InlineData("YES", VerdictKind.AllowOnce)]
    [InlineData("NO", VerdictKind.Deny)]
    public async Task A_rule_root_widened_to_a_roles_review_puts_what_it_matches_inside_the_copy_to_the_roles_holder_never_root_and_the_builder_waits_for_its_answer(string said, VerdictKind expected)
    {
        using var world = new World();
        Cast(world, """{"role":"reviewer","place":"machine","agent":"stub","account":"any"}""");
        var (_, copy, ask) = await Open(world);
        var cwd = System.Text.Json.JsonSerializer.Serialize(copy);
        string Rm(string at) => $$"""{"command":"rm -r {{at}}","cwd":{{cwd}},"description":"stub:say {{said}}"}""";   // the stub holder reads its answer in the description
        var first = ask(new PermissionAsk("exec_command", Rm("build/x")));
        var card = await QuestionAbout(world, "build/x");   // nothing matches: root's, who widens the rule to a review
        // a review is a rule root made in Settings
        await world.Work.Access.SetAsync(new Daoris.Access.Rule("builder", Daoris.Access.Call.Run, "rm -r {repo}/**", "machine", null, Daoris.Access.Effect.Ask, "reviewer", default, ""), world.Actors.Root, World.Bound);
        card = await QuestionAbout(world, "build/x");   // setting the rule changes the card, so it is read again
        Assert.Null((await world.WorkRows("question").PressAsync(new Press(card.Id, "yes", null, card.Version, world.Actors.Root), World.Bound)).Refusal);
        Assert.Equal(VerdictKind.AllowOnce, (await first).Kind);

        Assert.Equal(expected, (await ask(new PermissionAsk("exec_command", Rm("build/out")))).Kind);
        Assert.NotEqual(RowState.NeedsYou, (await QuestionAbout(world, "build/out")).State);   // a role's question never needed root
        // The rail's Calls card: the ask with the ruler's verdict (the role it gave the ask to) and who settled it, the holder's own actor.
        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Class == "permission" && r.Title.Words!.Parts!["verdict"].Key == "lines.verdict.role");
        Assert.Equal(("exec_command", "reviewer"), (call.Title.Words!.Args!["tool"], call.Title.Words.Parts!["verdict"].Parts!["role"].Args!["role"]));
        Assert.Equal(("actor.holder", expected == VerdictKind.AllowOnce ? "outcome.pass" : "outcome.red"), (call.Detail!.Words!.Parts!["by"].Key, call.Detail.Words.Parts["outcome"].Key));
        Assert.Equal(expected == VerdictKind.AllowOnce ? RowState.Done : RowState.Failed, call.State);
        Assert.StartsWith("request/", Assert.Single(call.Children));   // the request its question opened stands under it

        var home = ask(new PermissionAsk("Bash", Rm("~")));   // no place in the copy: the rule does not match, and root answers
        var outside = await QuestionAbout(world, "rm -r ~");
        await world.Work.AnswerAsync(new QuestionId(outside.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, World.Bound);
        Assert.Equal((RowState.NeedsYou, VerdictKind.Deny), (outside.State, (await home).Kind));
    }

    [Theory]
    [InlineData("stub", "stub-large")]
    public async Task The_builders_start_carries_the_model_and_effort_casting_gives_its_role_and_the_tier_that_ran_is_said(string agent, string? model)
    {
        using var world = new World();
        Cast(world, $$"""{"role":"builder","place":"machine","agent":"{{agent}}","account":"any","model":"{{model ?? "gpt-9"}}","effort":"high"}""");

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
        var (_, own, _) = await Open(world);

        var ask = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask");
        Assert.Equal(["role", "words"], ask.Fields.Select(f => f.Name));   // no line, session or sender: the tool is served on this line's connection
        var answer = await ask.Handler(new Dictionary<string, string> { ["role"] = "reviewer", ["words"] = $"is it sound? stub:say {said} fine" }, World.Bound).WaitAsync(World.Patience);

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
        var (line, own, _) = await Open(world);
        var ask = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask");
        using var cancel = new CancellationTokenSource();
        var given = ask.Handler(new Dictionary<string, string> { ["role"] = "reviewer", ["words"] = "Is it sound?" }, cancel.Token);   // nobody holds the reviewer: vacant
        var question = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question");
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => given);
        Assert.Equal(RowState.Off, (await World.RowWhere(world.WorkRows("question"), r => r.Id == question.Id && r.State != RowState.Waiting)).State);   // withdrawn: nobody answers it
        Assert.Equal((Outcome.Refused, "withdrawn by its asker"), (world.Bus.Find("review", question.Id["question/".Length..])!.End!.Outcome, world.Bus.Find("review", question.Id["question/".Length..])!.End!.Words));   // by ending its request
        Task<string> Panel() => ask.Handler(new Dictionary<string, string> { ["role"] = "panel", ["words"] = """How to key it? stub:say YES [{"idea":"by tree","reason":"r","effort":"small","risk":"low","reversible":true}]""" }, World.Bound).WaitAsync(World.Patience);
        Assert.Contains("no panel is cast here", await Panel());
        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Detail?.Words?.Key == "lines.call.refused.no-panel")).State);
        Cast(world, """{"role":"panel","place":"machine","agent":"stub","account":"any"},{"role":"supervisor","place":"machine","agent":"stub","account":"any"}""");

        Assert.Contains("1 of 1", await Panel());

        var call = await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Children.Count == 2);   // the panel holder's request, then the synthesis's
        Assert.Equal(("lines.call.tool", "ask"), (call.Title.Words!.Key, call.Title.Words.Args!["tool"]));
        Assert.DoesNotContain("answered", world.Facts(line).OfType<Called>().Last().Words);   // the synthesiser's own words; the count is Daoris's, said to the builder alone
    }

    [Fact]
    public async Task The_builders_ask_part_is_judged_as_ask_part_and_a_yes_opens_a_part_session_whose_landed_reference_reaches_the_asker_as_its_next_word_across_a_restart_and_a_part_that_would_close_a_cycle_is_refused()
    {
        using var world = new World();
        Cast(world, """{"role":"supervisor","place":"machine","agent":"stub","account":"any"}""");
        var (line, own, _) = await Open(world);
        var tool = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");
        Task<string> Ask(Tool by, string repo, string brief, string title = "Docs") => by.Handler(new Dictionary<string, string> { ["repository"] = repo, ["title"] = title, ["brief"] = brief }, World.Bound).WaitAsync(World.Patience);

        Assert.Contains("not a repository this home knows", await Ask(tool, "nowhere", "x"));
        Assert.Contains("this line's own", await Ask(tool, World.Id.Value, "x"));
        Assert.Contains("not asked: Red", await Ask(tool, "other", "write the docs\nstub:say NO not there"));   // the seed puts it to the supervisor
        var late = Ask(tool, "other", "write the docs\nstub:hold");
        await QuestionAbout(world, "stub:hold");
        world.Clock.Now += TimeSpan.FromMinutes(11);
        Assert.Contains("not asked: TimedOut", await late);
        var asker = new SessionId(line.Value);
        Assert.Empty(world.Work.PartsOf(asker));   // none of the three was asked of the repository

        await world.Work.Access.SetAsync(new Rule("builder", "ask.part", null, "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, CancellationToken.None);
        var asked = await Ask(tool, "other", "write the docs\nstub:hold");
        Assert.Equal(asked, await Ask(tool, "other", "asked again"));   // the same part asked again is the one there is, and nobody is asked
        var part = Titled(world, "Docs");
        Assert.Contains($"line/{part.Value}", (await World.RowWhere(world.WorkRows("ask"), r => r.Children.Contains($"line/{line.Value}"))).Children);   // a session of the asker's ask: the thread holds it
        Assert.Equal("write the docs\nstub:hold", world.Work.WordsOfSessions()[part.Value].Brief);   // the brief is the builder's own words, nothing of an ask's requirements added

        // The part's own builder, in its own line, asks back into the asker's repository: refused, nothing asked.
        await World.RowWhere(world.Lines.Rows, r => r.Kind == "part" && r.Id.Contains(part.Value, StringComparison.Ordinal));   // its line is open
        var copy = world.Facts(new SessionId(part.Value)).OfType<Started>().Single().CopyPath;
        var back = world.Spy.Started.First(r => r.WorkingDirectory == copy).Tools.Single(t => t.Name == "ask_part");
        Assert.Contains("cycle", await Ask(back, World.Id.Value, "back to you", "Back"));
        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Detail?.Words?.Key == "lines.call.refused.cycle")).State);
        Assert.DoesNotContain(world.Facts(line).OfType<Said>(), s => s.Key?.StartsWith("heard.part/", StringComparison.Ordinal) == true);   // nothing landed yet

        world.Reopen();   // the host ends with the part still open; the reply is written to the host that starts
        await world.Work.ExitAsync(part, "main@abc123", null, world.Actors.Root, World.Bound);
        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == $"heard.part/{part.Value}"), "the part's reply as a word");
        var word = world.Facts(line).OfType<Said>().Single(s => s.Key == $"heard.part/{part.Value}");
        Assert.Contains("main@abc123", word.Words);
        Assert.Contains("Docs", word.Words);
    }

    /// <summary>The session asked under a title: Work publishes no row for a session, its ledger names it.</summary>
    static SessionId Titled(World world, string title) => new(world.Work.WordsOfSessions().Single(p => p.Value.Title == title).Key);

    [Fact]
    public async Task A_part_whose_line_cannot_start_is_tried_again_where_the_failure_may_pass_and_given_up_where_it_cannot_so_its_asker_is_told()
    {
        using var world = new World();
        var (line, own, _) = await Open(world);
        var tool = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");
        await world.Work.Access.SetAsync(new Rule("builder", "ask.part", null, "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, CancellationToken.None);
        Task<string> Ask(string title) => tool.Handler(new Dictionary<string, string> { ["repository"] = "other", ["title"] = title, ["brief"] = "stub:hold" }, World.Bound);

        world.Taking.TakeFails.Enqueue(new IOException("git would not do that"));
        await Ask("Docs");
        await world.Taking.Failures.WaitAsync(World.Bound);
        world.Clock.Now += TimeSpan.FromMinutes(2);   // the usual first try again
        var docs = Titled(world, "Docs");
        await World.RowWhere(world.Lines.Rows, r => r.Kind == "part" && r.Id.Contains(docs.Value, StringComparison.Ordinal));   // its line started on the retry

        world.Taking.TakeFails.Enqueue(new InvalidOperationException("already taken"));   // not a failure that may pass: given up at once
        await Ask("More");
        var more = Titled(world, "More");
        var reply = await world.Work.ReplyAsync(more, World.Bound);
        Assert.Equal(Outcome.Refused, reply.Outcome);
        Assert.Contains("did not start", reply.Words);
        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == $"heard.part/{more.Value}"), "the asker told");
        var told = world.Facts(line).OfType<Said>().Single(s => s.Key == $"heard.part/{more.Value}").Words;
        Assert.Contains("was given up: its line did not start", told);
        Assert.DoesNotContain("given up: given up", told);   // said once
    }

    [Fact]
    public async Task A_start_that_keeps_failing_is_tried_at_one_four_and_sixteen_minutes_then_given_up_with_the_last_reason_and_a_decline_that_fails_is_logged_and_tried_again()
    {
        using var world = new World();
        var (line, own, _) = await Open(world);
        var tool = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");
        await world.Work.Access.SetAsync(new Rule("builder", "ask.part", null, "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, CancellationToken.None);
        for (var i = 1; i <= 4; i++) world.Taking.TakeFails.Enqueue(new IOException($"try {i}"));
        world.Taking.TakeFails.Enqueue(new IOException("a fifth, never asked for"));
        await tool.Handler(new Dictionary<string, string> { ["repository"] = "other", ["title"] = "Docs", ["brief"] = "stub:hold" }, World.Bound);
        var docs = Titled(world, "Docs");
        world.Work.FailNextExit = true;   // the decline's own close fails once
        for (var i = 1; i <= 4; i++)
        {
            await world.Taking.Failures.WaitAsync(World.Bound);
            world.Clock.Now += TimeSpan.FromMinutes(20);   // past each wait the unit sets
        }
        await world.LoggedSignal.WaitAsync(World.Bound);   // the decline failed once and was logged
        world.Clock.Now += TimeSpan.FromMinutes(20);
        var reply = await world.Work.ReplyAsync(docs, World.Bound);
        Assert.Equal(Outcome.Refused, reply.Outcome);
        Assert.Contains("try 4", reply.Words);   // the last reason
        Assert.Single(world.Taking.TakeFails);   // no fifth try
        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == $"heard.part/{docs.Value}"), "the asker told");
    }

    [Fact]
    public async Task A_part_asked_before_a_kill_that_took_the_calls_fact_is_still_told_to_its_asker_from_the_ledger()
    {
        using var world = new World();
        var (line, _, _) = await Open(world);
        var part = (await world.Work.PartAsync(new PartAsk(new RepoId("other"), "Docs", "x") { From = new SessionId(line.Value) }, world.Actors.Root, World.Bound)).Session!;   // asked, and the kill came before the call was written
        world.Reopen();
        await world.Work.ExitAsync(part, "main@abc123", null, world.Actors.Root, World.Bound);
        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == $"heard.part/{part.Value}" && s.Words.Contains("main@abc123")), "the part's reply as a word");
    }

    [Fact]
    public async Task A_part_is_minted_as_a_builder_actor_of_its_line_is_ended_when_its_part_ends_and_its_say_is_its_own_question_whose_answer_reaches_the_builder_across_a_restart_and_the_lines_end_withdraws()
    {
        using var world = new World();
        var (line, copy, _) = await Open(world);

        var opened = world.Facts(line).OfType<PartOpened>().Single();
        var builder = world.Actors.Get(opened.Actor!)!;
        Assert.Equal((ActorKind.Agent, "builder", line.Value, false), (builder.Kind, builder.Role, builder.Session, !Separation.Allows(builder, world.Actors.Root.Session)));   // whether it still runs is not read: its turn settled, and a part with nothing to tell parks
        var say = world.Spy.Started.Last().Tools.Single(t => t.Name == "say");
        Assert.Equal(("words", "told"), (string.Join(",", say.Fields.Select(f => f.Name)), await say.Handler(new Dictionary<string, string> { ["words"] = $"stuck at {Path.Combine(copy, "src")}" }, World.Bound)));   // nobody holds the role: it waits for its exit
        Assert.Equal(("stuck at src", "lines.call.told"), (world.Facts(line).OfType<Called>().Single().Asked, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call")).Detail!.Words!.Key));   // as rows show it; a key, never the English the agent reads

        world.Reopen();   // the host ends before the answer comes, and root answers it at its exit
        var heard = world.Questions(line)[0];
        await world.Answer(line, Outcome.Refused, "not yet");
        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == LineState.HeardKey("root", heard.Value) && s.Words.Contains("wait for")),
            "root's no told to the builder as its card says a no does");
        Assert.Single(world.Facts(line).OfType<Said>(), s => s.Key == LineState.HeardKey("root", heard.Value));   // told once, after the restart, from the request the line's own fact names
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the restarted part");
        Assert.Equal("told", await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "one more" }, World.Bound));
        await world.Lines.StopAsync(line, "done", world.Actors.Root, World.Bound);
        Assert.Equal("withdrawn by its asker", (await world.Work.HeardAsync(world.Questions(line)[1], World.Bound)).Words);   // the open say withdrawn by the line's end
        await world.Until(line, f => f.OfType<PartEnded>().Count() == 2, "the part ended");
        Assert.NotNull(world.Actors.Get(world.Facts(line).OfType<PartOpened>().Last().Actor!)!.Ended);
    }

    [Fact]
    public async Task A_say_nobody_answered_by_its_deadline_is_told_as_no_answer_and_never_as_a_no_of_the_builders_work()
    {
        using var world = new World();
        var (line, _, _) = await Open(world);
        var say = world.Spy.Started.Last().Tools.Single(t => t.Name == "say");
        await say.Handler(new Dictionary<string, string> { ["words"] = "stuck" }, World.Bound);
        var asked = world.Questions(line)[0];

        world.Clock.Now += TimeSpan.FromDays(2);

        await world.Until(line, f => f.OfType<Said>().Any(s => s.Key == LineState.HeardKey("timeout", asked.Value) && s.Words.StartsWith("Nobody answered", StringComparison.Ordinal) && !s.Words.Contains("NO")), "the deadline told");
    }

    [Fact]
    public async Task A_rule_written_by_hand_whose_role_nobody_holds_walks_its_ask_up_to_the_final_exit_where_it_is_denied_at_its_deadline()
    {
        using var world = new World();
        Cast(world, """{"role":"reviewer","place":"machine","agent":"stub","account":"any"}""");
        File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "policy.json"), """{"revision":0,"statements":[{"principal":"builder","action":"Teleport *","resource":"machine","effect":"review","reviewer":"permissions","made":"2026-01-01T00:00:00Z","by":"root"}]}""");
        var (_, _, ask) = await Open(world);

        var asking = ask(new PermissionAsk("Teleport", """{"to":"elsewhere"}"""));
        var exit = await QuestionAbout(world, "Teleport");
        world.Clock.Now += TimeSpan.FromHours(2);

        Assert.Equal(RowState.NeedsYou, exit.State);   // the exit's notice is root's to see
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
        Cast(world, """{"role":"builder","place":"machine","agent":"stub","account":"any","mode":"full"}""");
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
        Cast(world, """{"role":"builder","place":"machine","agent":"stub","account":"any","mode":"ask"}""");

        var line = await world.Start("Ask", "stub:mode bypassPermissions\nstub:allowkeys");
        var question = await QuestionAbout(world, "Write");   // the stub's ask names no place: no rule matches it, so root answers

        Assert.Equal(RowState.NeedsYou, question.State);
        Assert.Equal(RunMode.Ask, world.Spy.Started.First(r => r.Prompt.Contains("stub:allowkeys")).Mode);
        Assert.Equal("default", File.ReadAllText(Path.Combine(world.StubHome, "mode")));   // the harness's own ask mode, set before the prompt
        await world.Until(line, f => f.OfType<PartMode>().Any(), "the mode the agent reported next");   // what it reported once open, kept by what its asks come to, then later
        var opened = world.Facts(line).OfType<PartOpened>().Single();
        Assert.Equal((("asks", "default"), new PartMode(1, "full", "bypassPermissions", false)), ((opened.Access, opened.Mode), world.Facts(line).OfType<PartMode>().Single()));
    }

    [Fact]
    public async Task A_rule_that_denies_refuses_a_command_and_a_session_at_once_with_nobody_asked_and_the_call_says_it_was_denied()
    {
        using var world = new World();
        var actor = world.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Agent: "stub"));
        await world.Work.Access.SetAsync(new Rule("assistant", "run", "rm *", "machine", null, Effect.Deny, null, default, ""), world.Actors.Root, CancellationToken.None);
        var verdict = await RoleAsk.PermitAsync(world.Work, TimeSpan.FromMinutes(1), _ => (null, null), world.Scratch.Path, "stub",
            new PermissionAsk("Bash", """{"command":"rm build/tmp.txt"}"""), actor, CancellationToken.None).WaitAsync(World.Patience);   // no question waits: it came back
        Assert.Equal(VerdictKind.Deny, verdict.Kind);

        Cast(world, """{"role":"supervisor","place":"machine","agent":"stub","account":"any"}""");
        var (line, own, _) = await Open(world);
        await world.Work.Access.SetAsync(new Rule("*", "ask.part", null, "machine", null, Effect.Deny, null, default, ""), world.Actors.Root, CancellationToken.None);
        var session = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");
        Assert.Contains("denied by a rule", await session.Handler(new Dictionary<string, string> { ["repository"] = "other", ["title"] = "Docs", ["brief"] = "write the docs" }, World.Bound).WaitAsync(World.Patience));
        Assert.Empty(world.Work.PartsOf(new SessionId(line.Value)));   // nothing was asked of the repository
        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Detail?.Words?.Key == "lines.call.refused.denied")).State);
    }

    [Fact]
    public async Task A_part_is_decided_by_the_builders_own_role_at_the_repositorys_own_place_whatever_the_caller_would_claim()
    {
        using var world = new World();
        var (line, own, _) = await Open(world);
        await world.Work.Access.SetAsync(new Rule("builder", "ask.part", null, "machine/other", null, Effect.Deny, null, default, ""), world.Actors.Root, CancellationToken.None);
        var tool = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");

        Assert.Contains("denied by a rule", await tool.Handler(new Dictionary<string, string> { ["repository"] = "other", ["title"] = "Docs", ["brief"] = "write the docs" }, World.Bound).WaitAsync(World.Patience));
        Assert.Empty(world.Work.PartsOf(new SessionId(line.Value)));
    }

    [Fact]
    public async Task An_allowed_part_whose_opening_fails_is_a_failed_call()
    {
        using var world = new World();
        var (_, own, _) = await Open(world);
        await world.Work.Access.SetAsync(new Rule("builder", "ask.part", null, "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, CancellationToken.None);
        var tool = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");
        world.Work.FailNextPart = true;

        await Assert.ThrowsAnyAsync<Exception>(() => tool.Handler(new Dictionary<string, string> { ["repository"] = "other", ["title"] = "Docs", ["brief"] = "write the docs" }, World.Bound));

        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Title.Words?.Args?["tool"] == "ask_part")).State);
    }

    [Fact]
    public async Task A_part_whose_start_fails_after_roots_yes_is_a_failed_call_whose_grant_was_answered_yes()
    {
        using var world = new World();
        var (line, own, _) = await Open(world);
        await world.Work.Access.SetAsync(new Rule("builder", "ask.part", null, "machine", null, Effect.Ask, "root", default, ""), world.Actors.Root, CancellationToken.None);
        var tool = world.Spy.Started.First(r => r.WorkingDirectory == own).Tools.Single(t => t.Name == "ask_part");
        world.Work.FailAfterPart = true;

        var calling = tool.Handler(new Dictionary<string, string> { ["repository"] = "other", ["title"] = "Docs", ["brief"] = "write the docs" }, World.Bound);
        var card = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou);
        await world.Work.AnswerAsync(new QuestionId(card.Id["question/".Length..]), Outcome.Pass, "go on", world.Actors.Root, World.Bound);
        await Assert.ThrowsAnyAsync<Exception>(() => calling);

        Assert.Equal(Outcome.Pass, world.Facts(line).OfType<Replied>().Single().Outcome);
        Assert.Equal(RowState.Failed, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "call" && r.Title.Words?.Args?["tool"] == "ask_part")).State);
    }

    [Fact]
    public async Task A_says_question_stands_at_the_place_of_the_lines_repository_and_no_session_of_the_part_answers_it()
    {
        using var world = new World();
        world.Supervised = true;
        world.PlaceOverride = "machine/ws/r";
        File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"), """{"roles":[],"vacancyHours":0}""");   // nobody holds the role here: its exit is at once
        var (line, _, _) = await Open(world);
        var builder = world.Actors.Get(world.Facts(line).OfType<PartOpened>().Single().Actor!)!;

        await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "stuck" }, World.Bound);

        var question = new QuestionId(world.Facts(line).OfType<Called>().Single(c => c.Tool == "say").Question!);
        await World.RowWhere(world.WorkRows("question"), r => r.Kind == "tried" && r.Title.Words?.Parts?["place"].Args?["name"] == "ws/r");   // the seat looked for is at the repository's place
        await Assert.ThrowsAsync<WorkRefusedException>(() => world.Work.AnswerAsync(question, Outcome.Pass, "mine", builder, World.Bound));   // the part that made the work never answers its own say
        await world.Work.AnswerAsync(question, Outcome.Pass, "go on", world.Actors.Root, World.Bound);
    }
}
