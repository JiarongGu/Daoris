using Daoris.Access;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>The settings Work owns, as rows the window draws: the policy (a root's press writes a statement at once) and the machine's casting
/// settings (each saying where its value comes from, with *Clear*).</summary>
public class SettingsTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static JsonElement Said(string value, string key = "value") => JsonSerializer.SerializeToElement(new Dictionary<string, string> { [key] = value });

    /// <summary>A row as the source sends it first; the snapshot comes before any change, so the wait ends at once and the deadline only guards a row never sent.</summary>
    static async Task<Row> Shown(IRowSource source, string id)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in source.Watch(deadline.Token))
            if (change is Upserted u && u.Row.Id == id) return u.Row;
        throw new InvalidOperationException($"no row {id}");
    }

    [Fact]
    public async Task Root_picks_an_acts_effect_at_once_the_row_says_which_statement_decides_a_clear_makes_the_star_statement_apply_again_and_a_press_from_any_other_channel_changes_nothing()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        Effect Spend() => work.Access.Decide(Call.Of("land", "machine/ws/repo", "a")).Effect;
        var spend = await Shown(settings, "policy/land");
        Assert.Equal(("none", "work.setting.policy.source", "work.kind.*"), (spend.Class, spend.Detail!.Words!.Key, spend.Detail.Words.Parts!["action"].Key));   // the starting statement decides

        var agent = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder"));
        Assert.Equal("work.refused.permission", (await settings.PressAsync(new Press(spend.Id, "set", Said("policy/land/root"), spend.Version, agent), Ct)).Refusal!.Key);
        Assert.Equal("work.refused.permission", (await settings.PressAsync(new Press(spend.Id, "set", Said("policy/land/root"), spend.Version), Ct)).Refusal!.Key);
        Assert.Equal(Effect.Allow, Spend());

        var set = await settings.PressAsync(new Press(spend.Id, "set", Said("policy/land/root"), spend.Version, work.Actors.Root), Ct);
        Assert.Equal(("root", "work.kind.land"), (set.Row!.Class, set.Row.Detail!.Words!.Parts!["action"].Key));
        Assert.Equal(Effect.Ask, Spend());   // at once: no card, no accept
        Assert.Equal("work.refused.field", (await settings.PressAsync(new Press(spend.Id, "set", Said("policy/land/nonsense"), set.Row.Version, work.Actors.Root), Ct)).Refusal!.Key);
        set = await settings.PressAsync(new Press(spend.Id, "set", Said("policy/land/deny"), set.Row.Version, work.Actors.Root), Ct);   // a deny is a pick like the others, and root's press is not refused by it
        Assert.Equal(("deny", Effect.Deny), (set.Row!.Class, work.Access.Decide(Call.Of("land", "machine/ws/repo", "a")).Effect));

        var cleared = await settings.PressAsync(new Press(spend.Id, "clear", null, set.Row.Version, work.Actors.Root), Ct);
        Assert.Equal(("none", "work.kind.*"), (cleared.Row!.Class, cleared.Row.Detail!.Words!.Parts!["action"].Key));
        Assert.Equal(Effect.Allow, Spend());
    }

    [Fact]
    public async Task A_machine_setting_is_set_within_its_bounds_and_cleared_says_where_its_value_comes_from_and_a_file_beyond_them_reads_as_the_default()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var vacancy = await Shown(settings, "times/vacancyHours");
        Assert.Equal(("24", "work.setting.source.default", 0), (vacancy.Class, vacancy.Detail!.Words!.Key, vacancy.Acts.Count));

        var set = await settings.PressAsync(new Press(vacancy.Id, "set", Said("6"), vacancy.Version, work.Actors.Root), Ct);
        Assert.Equal(("6", "work.setting.source.file", "clear"), (set.Row!.Class, set.Row.Detail!.Words!.Key, set.Row.Acts.Single().Verb));
        Assert.Equal(6, new Casting(s.Path).Read().VacancyHours);
        foreach (var (row, bad) in new[] { (vacancy, "-1"), (vacancy, "1e9"), (vacancy, "721"), (await Shown(settings, "times/turnMinutes"), "0") })
            Assert.Equal("work.setting.refused.number", (await settings.PressAsync(new Press(row.Id, "set", Said(bad), null, work.Actors.Root), Ct)).Refusal!.Key);

        var cleared = await settings.PressAsync(new Press(vacancy.Id, "clear", null, null, work.Actors.Root), Ct);
        Assert.Equal(("24", "work.setting.source.default", 0), (cleared.Row!.Class, cleared.Row.Detail!.Words!.Key, cleared.Row.Acts.Count));
        Assert.Equal(SeatTable.DefaultVacancyHours, new Casting(s.Path).Read().VacancyHours);
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), "{\"roles\":[],\"vacancyHours\":1e9,\"turnMinutes\":1e9}");
        var table = new Casting(s.Path).Read();
        Assert.Equal((SeatTable.DefaultVacancyHours, SeatTable.DefaultTurnMinutes), (table.VacancyHours, table.TurnMinutes));
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), "{\"roles\":[],\"vacancyHours\":48,\"bogus\":1}"); Assert.Equal(48, new Casting(s.Path).Read().VacancyHours);   // an unknown key leaves the table unreadable, the number still the file's, as Settings shows it
    }

    [Fact]
    public async Task Each_cast_role_offers_its_mode_own_by_default_and_a_pick_writes_it_to_its_casting_row_own_never_written()
    {
        using var s = new Scratch();
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), """{"roles":[{"role":"builder","place":"machine/r","agent":"claude-code","account":"any","model":"m"}]}""");
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var mode = await Shown(settings, "mode/machine/r/builder");
        Assert.Equal(("own", "role.builder", 3), (mode.Class, mode.Title.Words!.Parts!["role"].Key, mode.Children.Count));

        Assert.Equal("work.refused.permission", (await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/ask"), mode.Version), Ct)).Refusal!.Key);   // root's channel alone
        var set = await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/ask"), mode.Version, work.Actors.Root), Ct);
        Assert.Equal("ask", set.Row!.Class);
        Assert.Equal(("ask", "m"), (new Casting(s.Path).Read().Rows.Single().Mode, new Casting(s.Path).Read().Rows.Single().Model));
        using (new FileStream(System.IO.Path.Combine(s.Path, "casting.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            Assert.Equal("ask", new Casting(s.Path).Read().Rows.Single().Mode);   // a writer holds it open: a read shares it, so neither refuses the other
        var casting = System.IO.Path.Combine(s.Path, "casting.json");
        using (new FileStream(casting, FileMode.Open, FileAccess.Read, FileShare.Read))   // held without delete sharing: the replace cannot be made
            Assert.False(new Casting(s.Path).WriteSetting("turnMinutes", 5));
        using (new FileStore(s.Path).Lock("casting", TimeSpan.FromSeconds(1)))   // another edit between its read and its write: this one waits its bound, then refuses
            Assert.False(new Casting(s.Path).WriteSetting("turnMinutes", 5));
        Assert.Equal(["casting.json"], Directory.GetFiles(s.Path, "casting*").Select(System.IO.Path.GetFileName));   // nothing lost, no temp or lock left behind
        Assert.True(new Casting(s.Path).WriteSetting("turnMinutes", 5));
        await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/own"), null, work.Actors.Root), Ct);
        Assert.DoesNotContain("\"mode\"", File.ReadAllText(System.IO.Path.Combine(s.Path, "casting.json")));
    }

    [Fact]
    public async Task A_settings_press_needs_configure_naming_it_in_its_refusal_and_a_rule_gives_it_to_a_role_without_giving_the_write_of_rules()
    {
        using var s = new Scratch();
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), """{"roles":[{"role":"builder","place":"machine/r","agent":"claude-code","account":"any","model":"m"}]}""");
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var mode = await Shown(settings, "mode/machine/r/builder");
        var asked = new Press(mode.Id, "set", Said("mode/machine/r/builder/ask"), null, work.Holder());
        var refused = (await settings.PressAsync(asked, Ct)).Refusal!;
        Assert.Equal(("work.refused.permission", Acts.Configure), (refused.Key, refused.Args!["act"]));
        await work.Access.SetAsync(new Rule("reader", Acts.Configure, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Root, Ct);
        Assert.Equal("ask", (await settings.PressAsync(asked, Ct)).Row!.Class);
        var rule = await Shown(settings, "policy/land");   // writing a rule is `grant`, which it was not given
        Assert.Equal("work.refused.permission", (await settings.PressAsync(new Press(rule.Id, "set", Said("policy/land/root"), null, work.Holder()), Ct)).Refusal!.Key);
    }

    [Fact]
    public async Task A_machine_number_needs_configure_like_every_other_setting()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var turn = await Shown(settings, "times/turnMinutes");
        var press = new Press(turn.Id, "set", Said("5"), null, work.Holder());
        Assert.Equal("work.refused.permission", (await settings.PressAsync(press, Ct)).Refusal!.Key);
        Assert.NotEqual(5, new Casting(s.Path).Read().TurnMinutes);   // nothing was written
        await work.Access.SetAsync(new Rule("reader", Acts.Configure, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Root, Ct);
        Assert.Null((await settings.PressAsync(press, Ct)).Refusal);
        Assert.Equal(5, new Casting(s.Path).Read().TurnMinutes);
    }

    [Fact]
    public async Task Casting_a_role_the_host_offers_at_the_machine_keeps_its_mode_and_with_the_same_agent_its_model_and_effort_and_names_no_role()
    {
        using var s = new Scratch();
        using var work = s.Work(machine: (["concierge"], () => [("claude-code", "any", null), ("claude-code", "a1", "Work"), ("codex-acp", "any", null)]));
        var settings = work.Rows.Single(r => r.Kind == "setting");
        const string Id = "cast/machine/concierge";
        Task<Answer> Cast(string pick, Row row, bool root = true) => settings.PressAsync(new Press(row.Id, "set", Said($"{Id}/{pick}"), null, root ? work.Actors.Root : null), Ct);
        Seat Held() => new Casting(s.Path).Read().Rows.Single(r => r.Role == "concierge");

        var cast = await Shown(settings, Id);
        Assert.Equal("work.setting.cast.vacant", cast.Detail!.Words!.Key);
        Assert.Equal([$"{Id}/claude-code/any", $"{Id}/claude-code/a1", $"{Id}/codex-acp/any"], cast.Children);
        Assert.Equal("work.refused.permission", (await Cast("claude-code/a1", cast, root: false)).Refusal!.Key);
        Assert.Equal("work.refused.field", (await Cast("gemini/any", cast)).Refusal!.Key);   // only what is offered
        Assert.DoesNotContain(new Casting(s.Path).Read().Rows, r => r.Role == "concierge");

        await Cast("claude-code/a1", cast);
        Assert.Equal(new Seat("concierge", "machine", "claude-code", "a1"), Held());
        Assert.Equal(("work.setting.cast.holder", "Work"), ((await Shown(settings, Id)).Detail!.Words!.Key, (await Shown(settings, Id)).Detail!.Words!.Args!["account"]));   // the account by its name, never its id
        var mode = await Shown(settings, "mode/machine/concierge");
        await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/concierge/ask"), mode.Version, work.Actors.Root), Ct);
        new Casting(s.Path).Write("machine", [new Seat("concierge", "machine", "claude-code", "a1", "m", "high", "ask")], []);

        await Cast("claude-code/any", cast);
        Assert.Equal(new Seat("concierge", "machine", "claude-code", "any", "m", "high", "ask"), Held());   // another account of the same agent: model, effort and mode stay
        Assert.Equal("work.setting.cast.holder.any", (await Shown(settings, Id)).Detail!.Words!.Key);
        await Cast("codex-acp/any", cast);
        Assert.Equal(new Seat("concierge", "machine", "codex-acp", "any", null, null, "ask"), Held());   // another agent: its model and effort do not carry over, the mode does
    }

    [Fact]
    public async Task The_starting_statements_are_written_out_and_root_changes_or_deletes_each_the_files_of_a_landing_are_a_statement_of_their_own_beside_the_pathless_choice_and_every_press_writes_at_once()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        async Task Press(string id, string verb, JsonElement? said = null) { var row = await Shown(settings, id); await settings.PressAsync(new Press(id, verb, said, row.Version, work.Actors.Root), Ct); }
        Effect Publish() => work.Access.Decide(Call.Of("ask.part", "machine/ws/repo", "a", "builder")).Effect;   // what a builder's part actually gets
        string Landing(string path) => work.Access.Decide(Call.Of("land", "machine/ws/repo", "a", null, [path])) is var d && d.Effect == Effect.Allow ? "allow" : d.Resolver!;

        Assert.Equal(("none", "daoris.json\ndaoris.lock\n**/.claude/**\n**/.codex/**\n.mcp.json"), ((await Shown(settings, "policy/land")).Class, (await Shown(settings, "policy/land/paths/files")).Form!.Initial));
        var named = await Shown(settings, "policy/land/paths");   // the landing's statement for files is shown beside the act's own row
        Assert.Equal(("root", Words.List(["daoris.json", "daoris.lock", "**/.claude/**", "**/.codex/**", ".mcp.json"])), (named.Class, named.Title.Words!.Args!["paths"]));
        await Press("policy/land/paths/files", "set", Said("canon/**\nsrc/**", "pattern"));   // the files of the landing statement: replaced at once
        Assert.Equal(["root", "allow"], [Landing("src/a.cs"), Landing("daoris.json")]);
        var written = JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(s.Path, "policy.json")))!["rules"]!.AsArray().Select(r => (string)r!["act"]!).Where(a => a != "run").Order().ToList();
        Assert.Equal(["*", "ask.part", "land"], written);   // the first write wrote out the starting statements

        await Press("policy/land", "set", Said("policy/land/role:supervisor"));   // the pathless choice, beside the statement with files
        Assert.Equal(["supervisor", "root"], [Landing("x.cs"), Landing("src/a.cs")]);   // the strictest of those that match
        await Press("policy/land/paths/files", "set", Said("", "pattern"));   // none typed: that statement is removed
        Assert.Equal("supervisor", Landing("src/a.cs"));

        Assert.Equal(Effect.Ask, Publish());
        await Press("policy/ask.part", "set", Said("policy/ask.part/root"));   // the row writes the builder's own rule, the seed's key
        Assert.Equal(IReviews.Root, work.Access.Decide(Call.Of("ask.part", "machine/ws/repo", "a", "builder")).Resolver);
        await Press("policy/ask.part", "clear");   // nothing is out of root's reach
        Assert.Equal(Effect.Allow, Publish());   // `*` applies again, and the row says which statement gave it
        var publish = await Shown(settings, "policy/ask.part");
        Assert.Equal("work.kind.*", publish.Detail!.Words!.Parts!["action"].Key);
        Assert.Equal("work.setting.policy.builder.part", publish.Title.Words!.Key);   // the row says what it governs: a builder's session asked of another repository
        Assert.Contains("policy/ask.part/none", publish.Children);
        Assert.DoesNotContain("policy/ask.part/role:panel", publish.Children);   // a panel answers a brainstorm, never an act
    }

    [Fact]
    public async Task A_rule_with_a_lifetime_says_its_end_or_its_session_offers_only_remove_and_remove_takes_it_out()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var session = await work.Opened(await work.SayAsync("go", work.Actors.Root, Ct), new RepoId("alpha"), "the api", "b");
        await work.Access.SetAsync(new Rule("builder", Call.Run, "npm test *", "machine/ws", null, Effect.Allow, null, default, "", Until: clock.Now.AddHours(1)), work.Actors.Root, Ct);
        await work.Access.SetAsync(new Rule("builder", Call.Run, "npm run *", "machine/ws", null, Effect.Allow, null, default, "", Session: session.Value), work.Actors.Root, Ct);
        var settings = work.Rows.Single(r => r.Kind == "setting");
        async Task<Row> RuleOf(string pattern)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await foreach (var change in settings.Watch(deadline.Token))
                if (change is Upserted { Row: { Kind: "rule" } r } && r.Title.Words?.Args?.GetValueOrDefault("pattern") == pattern) return r;
            throw new InvalidOperationException($"no rule {pattern}");
        }
        var timed = await RuleOf("npm test *");
        Assert.Equal(("work.rule.detail.until", clock.Now.AddHours(1), "remove"), (timed.Detail!.Words!.Key, timed.Detail.Words.Times!["until"], string.Join(",", timed.Acts.Select(a => a.Verb))));
        var held = await RuleOf("npm run *");
        Assert.Equal(("work.rule.detail.session", "the api", "remove"), (held.Detail!.Words!.Key, held.Detail.Words.Args!["title"], string.Join(",", held.Acts.Select(a => a.Verb))));
        Assert.Null((await settings.PressAsync(new Press(timed.Id, "remove", null, timed.Version, work.Actors.Root), Ct)).Refusal);
        Assert.DoesNotContain(work.Access.Standing().Rules, r => r.Pattern == "npm test *");
    }

    [Fact]
    public async Task A_time_grant_on_a_compound_command_adds_a_timed_allow_for_the_part_with_none_and_leaves_an_always_that_already_stands_as_it_is()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        await work.Access.SetAsync(new Rule("builder", Call.Run, "make docs *", "machine/ws/repo", null, Effect.Allow, null, default, ""), work.Actors.Root, Ct);
        var id = await work.AskRun(new Question("line:l:t", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
            { Place = "machine/ws/repo", ActKind = Call.Run, Suggestion = new("builder", ["make docs *", "make lint *"]) }, Ct);
        var card = await Shown(work.Rows.Single(r => r.Kind == "question"), $"question/{id.Value}");
        Assert.Null((await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(card.Id, "for-60", null, card.Version, work.Actors.Root), Ct)).Refusal);
        var rules = work.Access.Standing().Rules;
        Assert.Null(rules.Single(r => r.Pattern == "make docs *").Until);   // not downgraded
        Assert.Equal(clock.Now.AddHours(1), rules.Single(r => r.Pattern == "make lint *").Until);
    }

    [Fact]
    public async Task The_roots_always_keeps_one_statement_its_pattern_as_they_left_it_allowed_or_reviewed_evaluated_from_memory_its_uses_written_without_waiting_and_Settings_lists_saves_and_removes_it()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), """{"roles":[{"role":"supervisor","place":"machine","agent":"stub","account":"any"}]}""");
        Decision Asked(string command, string place = "machine/ws/repo") => work.Access.Decide(Call.Running("builder", place, "line:l", [p => p == command || p.EndsWith(" *") && (command + " ").StartsWith(p[..^1])]));
        var questions = work.Rows.Single(r => r.Kind == "question");
        async Task<Row> Always(string verb, string pattern, params string[] suggested)
        {
            var id = await work.AskRun(new Question("line:l:" + verb, "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
                { Place = "machine/ws/repo", ActKind = Call.Run, Suggestion = new("builder", suggested is [] ? ["npm test *"] : suggested) }, Ct);
            var card = await Shown(questions, $"question/{id.Value}");
            Assert.Equal((suggested is [] ? "npm test *" : string.Join('\n', suggested), "pattern"), (card.Form!.Initial, card.Form.Field));   // the narrow suggestions, a line each, which root may widen
            Assert.Equal("work.refused.permission", (await questions.PressAsync(new Press(card.Id, verb, Said(pattern, "pattern"), card.Version, work.Holder()), Ct)).Refusal!.Key);   // root's channel alone
            Assert.Null((await questions.PressAsync(new Press(card.Id, verb, Said(pattern, "pattern"), card.Version, work.Actors.Root), Ct)).Refusal);   // never refused
            Assert.Equal(Outcome.Pass, (await work.Answer(id)).Outcome);   // the ask that made it is allowed as a yes is
            return await Shown(questions, card.Id);
        }
        Assert.Equal("work.answer.broad", (await Always("always-repository", "npm *")).Detail!.Words!.Key);   // an allow broader than any suggestion is said on the card
        Assert.NotEqual("work.answer.broad", (await Always("always-repository", "npm test *")).Detail!.Words!.Key);
        await work.Access.SetAsync(new Rule("builder", Call.Run, "npm test *", "machine/ws/repo", null, Effect.Ask, "supervisor", default, ""), work.Actors.Root, Ct);   // a role's review, set in Settings
        await Always("always-repository", "", "make docs *", "make lint *");   // a compound's always: a statement a part, the suggestions kept where the field says none
        Assert.Equal((Effect.Allow, Effect.Allow), (Asked("make docs html").Effect, Asked("make lint").Effect));
        var many = await Shown(questions, "question/" + (await work.AskRun(new Question("line:l:many", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
            { Place = "machine/ws/repo", ActKind = Call.Run, Suggestion = new("builder", ["yarn test *"]) }, Ct)).Value);
        var six = new Press(many.Id, "always-repository", Said("a\nb\nc\nd\ne\nf", "pattern"), many.Version, work.Actors.Root);
        Assert.Equal("work.rule.refused.many", (await questions.PressAsync(six, Ct)).Refusal!.Key);   // never cut short in silence
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var settings = work.Rows.Single(r => r.Kind == "setting");
        async Task<Row> RuleOf(IAsyncEnumerator<RowChange> feed, string pattern)
        {
            while (await feed.MoveNextAsync()) if (feed.Current is Upserted { Row: { Kind: "rule" } r } && r.Form?.Initial == pattern) return r;
            throw new InvalidOperationException($"no statement {pattern}");
        }
        async Task<Row> Listed(string pattern) { await using var once = settings.Watch(deadline.Token).GetAsyncEnumerator(); return await RuleOf(once, pattern); }
        await using var feed = settings.Watch(deadline.Token).GetAsyncEnumerator();
        Assert.Equal("work.rule.unused", (await RuleOf(feed, "npm *")).Detail!.Words!.Key);   // as Settings is opened

        Assert.All(new[] { "npm run build", "npm ci" }, command => Assert.Equal(Effect.Allow, Asked(command).Effect));   // as root left it, at its group and below
        var role = Asked("npm test -- --watch=false");
        Assert.Equal((Effect.Ask, "supervisor"), (role.Effect, role.Resolver));   // both match: the stricter
        using (File.Open(System.IO.Path.Combine(s.Path, "policy.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(Effect.Allow, Asked("npm run lint").Effect);   // from memory: an ask reads no file while the policy is as it was
        Assert.All(new[] { Asked("npm run build", "machine/else"), Asked("curl x") }, d => Assert.Equal(Effect.Ask, d.Effect));   // nothing matches here: root
        JsonNode Stored(string pattern = "npm *") => JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(s.Path, "policy.json")))!["rules"]!.AsArray().Single(r => (string)r!["pattern"]! == pattern)!;
        Assert.Equal(("builder", "machine/ws/repo", "allow", work.Actors.Root.Id, clock.Now, 0), ((string)Stored()["role"]!, (string)Stored()["place"]!, ((string)Stored()["effect"]!).ToLowerInvariant(), (string)Stored()["by"]!, (DateTimeOffset)Stored()["made"]!, (int)Stored()["uses"]!));
        clock.Now += TimeSpan.FromMinutes(1);
        using (new FileStore(s.Path).Lock("policy-write", TimeSpan.Zero))   // held elsewhere: the use is counted and its write waits for the next, never for the lock
            Assert.Equal(Effect.Allow, await Task.Run(() => Asked("npm run docs").Effect).WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, (int)Stored()["uses"]!);
        Asked("npm run lint");
        Assert.Equal((5, clock.Now), ((int)Stored()["uses"]!, (DateTimeOffset)Stored()["used"]!));   // the first use a minute past the last write writes them

        var rule = await RuleOf(feed, "npm *");   // a use never refreshes Settings: the written count does
        var title = rule.Title.Words!;   // as the card's always said it
        Assert.Equal(("work.rule.with", "npm *", clock.Now, false), (title.Key, title.Args!["pattern"], rule.Detail!.Words!.Times!["last"], rule.Detail.Words.Args!.ContainsKey("used")));   // its label leads with its pattern; its last use is in its detail, which the window draws in local time
        Assert.Equal(("work.rule.allow", "work.rule.scope.place", "ws/repo", "5", "actor.root", "answer:root,answer:deny,answer:role:supervisor,remove", true, "set"), (title.Parts!["answer"].Key, title.Parts["scope"].Key, title.Parts["scope"].Parts!["place"].Args!["name"],
            rule.Detail!.Words!.Args!["uses"], rule.Detail.Words.Parts!["by"].Key, string.Join(",", rule.Acts.Select(a => a.Verb)), rule.Acts.All(a => a.Confirm), rule.Form!.Send.Verb));   // its effect set to any other, held
        Assert.Equal(["work.rule.act.answers", "work.rule.act.answers", "work.rule.act.answers", null], rule.Acts.Select(a => a.Menu?.Key));   // the other effects are one menu's items, Remove a button of its own
        Assert.Equal("work.rule.seed", (await Listed("Read {repo}/**")).Detail!.Words!.Parts!["by"].Key);   // the starting statements are of the same list, Daoris's default
        Assert.Equal("work.refused.permission", (await settings.PressAsync(new Press(rule.Id, "set", Said("npm run *", "pattern"), rule.Version, work.Holder()), Ct)).Refusal!.Key);
        Assert.Equal("work.refused.field", (await settings.PressAsync(new Press(rule.Id, "set", Said(" ", "pattern"), rule.Version, work.Actors.Root), Ct)).Refusal!.Key);   // a statement keeps some pattern
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "set", Said("npm run *", "pattern"), rule.Version, work.Actors.Root), Ct)).Refusal);   // saved as edited
        Assert.Equal((Effect.Allow, Effect.Ask), (Asked("npm run lint").Effect, Asked("npm ci").Effect));
        rule = await Listed("npm run *");
        Assert.Equal("work.refused.permission", (await settings.PressAsync(new Press(rule.Id, "answer:root", null, rule.Version, work.Holder()), Ct)).Refusal!.Key);
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "answer:root", null, rule.Version, work.Actors.Root), Ct)).Refusal);   // root's, with no hand in policy.json
        Assert.Equal((IReviews.Root, 6), ((string)Stored("npm run *")["resolver"]!, (int)Stored("npm run *")["uses"]!));   // stored, its uses counted once: five written, one in memory
        var next = Asked("npm run lint");
        Assert.Equal((Effect.Ask, "npm run *"), (next.Effect, next.Rule!.Pattern));   // and the next ask follows it
        rule = await Listed("npm run *");
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "remove", null, rule.Version, work.Actors.Root), Ct)).Refusal);
        Assert.Null(Asked("npm run lint").Rule);
    }

    [Fact]
    public async Task A_policy_file_that_cannot_be_read_is_shown_as_unreadable_and_the_starting_rules_are_not_listed_as_standing()
    {
        using var s = new Scratch();
        File.WriteAllText(System.IO.Path.Combine(s.Path, "policy.json"), """{"revision":3,"statements":[]}""");
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var seen = new List<Row>();
        try { await foreach (var change in settings.Watch(deadline.Token)) if (change is Upserted u) seen.Add(u.Row); }
        catch (OperationCanceledException) { }
        Assert.Equal("work.setting.policy.unreadable.detail", Assert.Single(seen, r => r.Id == "policy/unreadable").Detail!.Words!.Key);
        Assert.DoesNotContain(seen, r => r.Kind == "rule" || r.Id.StartsWith("policy/land", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_rule_of_an_act_naming_a_role_says_that_role_on_its_row_and_the_acts_own_row_does_not_read_none_where_a_role_scoped_rule_decides_for_that_role()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        await work.Access.SetAsync(new Rule("builder", "land", null, "machine", null, Effect.Deny, null, default, ""), work.Actors.Root, Ct);
        var act = await Shown(settings, "policy/land");
        Assert.Equal(("deny", "work.setting.policy.source.role"), (act.Class, act.Detail!.Words!.Key));   // the strictest a role meets, said with its role
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var roles = new List<string>();
        await foreach (var change in settings.Watch(deadline.Token))
        {
            if (change is Upserted { Row: { Kind: "rule" } r } && r.Title.Words is { Key: "work.rule.of" or "work.rule.of.paths" } w) roles.Add(w.Parts!["role"].Key);
            if (roles.Count >= 4) break;
        }
        Assert.Equal(2, roles.Count(k => k == "work.rule.anyrole"));   // the starting rules for any role
        Assert.Equal(2, roles.Count(k => k != "work.rule.anyrole"));   // the builder's, by its own words
    }

    [Fact]
    public async Task A_mode_that_leaves_the_gate_deciding_a_roles_commands_is_roots_alone_and_one_toward_ask_passes_with_configure()
    {
        using var s = new Scratch();
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), """{"roles":[{"role":"builder","place":"machine/r","agent":"claude-code","account":"any","mode":"ask"}]}""");
        using var work = s.Work();
        await work.Access.SetAsync(new Rule("assistant", Acts.Configure, null, "machine", null, Effect.Allow, null, default, ""), work.Actors.Root, Ct);
        var by = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var mode = await Shown(settings, "mode/machine/r/builder");

        Assert.Equal("work.refused.wider", (await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/own"), null, by), Ct)).Refusal!.Key);
        Assert.Equal("ask", new Casting(s.Path).Read().Rows.Single().Mode);
        Assert.Null((await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/own"), null, work.Actors.Root), Ct)).Refusal);   // root's
        Assert.Null((await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/ask"), null, by), Ct)).Refusal);   // toward ask
        Assert.Equal("ask", new Casting(s.Path).Read().Rows.Single().Mode);
    }
}
