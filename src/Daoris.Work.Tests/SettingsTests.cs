using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>The settings Work owns, as rows the window draws: the risk policy (a change is a proposal only the owner's channel accepts) and the machine's casting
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
    public async Task A_policy_change_is_a_proposal_listing_each_change_in_words_the_reader_translates_that_only_the_owners_channel_accepts_bound_to_the_card_they_saw()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var spend = await Shown(settings, "risk/spend.money");
        Assert.Equal(("none", "work.setting.risk.source.default"), (spend.Class, spend.Detail!.Words!.Key));

        var set = await settings.PressAsync(new Press(spend.Id, "set", Said("risk/spend.money/owner"), spend.Version), Ct);
        Assert.NotNull(set.Row);
        Assert.Equal(Class.None, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);   // only a proposal: nothing changed yet
        var proposal = await Shown(settings, "proposal/policy");
        Assert.Equal((Shape.Card, RowState.NeedsYou), (proposal.Shape, proposal.State));
        Assert.True(proposal.Acts.Single(a => a.Verb == "accept").Confirm);   // one held press
        var change = await Shown(settings, Assert.Single(proposal.Children));   // each change a line of its own: the act and the class in the reader's language, no id
        Assert.Equal((Shape.Line, "work.policy.change", "work.kind.spend.money", "work.setting.option.owner", null), (change.Shape, change.Title.Words!.Key, change.Title.Words.Parts!["kind"].Key, change.Title.Words.Parts["value"].Key, change.Title.Words.Args));

        var agent = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
        var refused = await settings.PressAsync(new Press(proposal.Id, "accept", null, proposal.Version, agent), Ct);
        Assert.Equal("work.refused.channel", refused.Refusal!.Key);
        Assert.Equal("work.refused.version", (await settings.PressAsync(new Press(proposal.Id, "accept", null, null, work.Actors.Owner), Ct)).Refusal!.Key);
        Assert.Equal(Class.None, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);

        var accepted = await settings.PressAsync(new Press(proposal.Id, "accept", null, proposal.Version, work.Actors.Owner), Ct);
        Assert.NotNull(accepted.Row);
        Assert.Equal(Class.Owner, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);
        var now = await Shown(settings, "risk/spend.money");
        Assert.Equal(("owner", "work.setting.risk.source.record"), (now.Class, now.Detail!.Words!.Key));
    }

    [Fact]
    public async Task A_machine_setting_is_set_within_its_bounds_and_cleared_says_where_its_value_comes_from_and_a_file_beyond_them_reads_as_the_default()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var vacancy = await Shown(settings, "machine/vacancyHours");
        Assert.Equal(("24", "work.setting.source.default", 0), (vacancy.Class, vacancy.Detail!.Words!.Key, vacancy.Acts.Count));

        var set = await settings.PressAsync(new Press(vacancy.Id, "set", Said("6"), vacancy.Version), Ct);
        Assert.Equal(("6", "work.setting.source.file", "clear"), (set.Row!.Class, set.Row.Detail!.Words!.Key, set.Row.Acts.Single().Verb));
        Assert.Equal(6, new Casting(s.Path).Read().VacancyHours);
        foreach (var (row, bad) in new[] { (vacancy, "-1"), (vacancy, "1e9"), (vacancy, "721"), (await Shown(settings, "machine/turnMinutes"), "0") })
            Assert.Equal("work.setting.refused.number", (await settings.PressAsync(new Press(row.Id, "set", Said(bad), null), Ct)).Refusal!.Key);

        var cleared = await settings.PressAsync(new Press(vacancy.Id, "clear", null, null), Ct);
        Assert.Equal(("24", "work.setting.source.default", 0), (cleared.Row!.Class, cleared.Row.Detail!.Words!.Key, cleared.Row.Acts.Count));
        Assert.Equal(Casting.DefaultVacancyHours, new Casting(s.Path).Read().VacancyHours);
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), "{\"roles\":[],\"vacancyHours\":1e9,\"turnMinutes\":1e9}");
        var table = new Casting(s.Path).Read();
        Assert.Equal((Casting.DefaultVacancyHours, Casting.DefaultTurnMinutes), (table.VacancyHours, table.TurnMinutes));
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

        Assert.Equal("work.refused.channel", (await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/ask"), mode.Version), Ct)).Refusal!.Key);   // the owner's channel alone
        var set = await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/ask"), mode.Version, work.Actors.Owner), Ct);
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
        await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/r/builder/own"), null, work.Actors.Owner), Ct);
        Assert.DoesNotContain("\"mode\"", File.ReadAllText(System.IO.Path.Combine(s.Path, "casting.json")));
    }

    [Fact]
    public async Task Casting_a_role_the_host_offers_at_the_machine_keeps_its_mode_and_with_the_same_agent_its_model_and_effort_and_names_no_role()
    {
        using var s = new Scratch();
        using var work = s.Work(machine: new MachineCasting(["concierge"], () => [new("claude-code", "any"), new("claude-code", "a1", "Work"), new("codex-acp", "any")]));
        var settings = work.Rows.Single(r => r.Kind == "setting");
        const string Id = "cast/machine/concierge";
        Task<Answer> Cast(string pick, Row row, bool owner = true) => settings.PressAsync(new Press(row.Id, "set", Said($"{Id}/{pick}"), null, owner ? work.Actors.Owner : null), Ct);
        Casted Held() { var h = new Casting(s.Path).Read().Rows.Single(r => r.Role == "concierge"); return new(h.Agent, h.Account, h.Model, h.Effort, h.Mode); }

        var cast = await Shown(settings, Id);
        Assert.Equal("work.setting.cast.vacant", cast.Detail!.Words!.Key);
        Assert.Equal([$"{Id}/claude-code/any", $"{Id}/claude-code/a1", $"{Id}/codex-acp/any"], cast.Children);
        Assert.Equal("work.refused.channel", (await Cast("claude-code/a1", cast, owner: false)).Refusal!.Key);
        Assert.Equal("work.refused.field", (await Cast("gemini/any", cast)).Refusal!.Key);   // only what is offered
        Assert.DoesNotContain(new Casting(s.Path).Read().Rows, r => r.Role == "concierge");

        await Cast("claude-code/a1", cast);
        Assert.Equal(new Casted("claude-code", "a1", null, null, "own"), Held());
        Assert.Equal(("work.setting.cast.holder", "Work"), ((await Shown(settings, Id)).Detail!.Words!.Key, (await Shown(settings, Id)).Detail!.Words!.Args!["account"]));   // the account by its name, never its id
        var mode = await Shown(settings, "mode/machine/concierge");
        await settings.PressAsync(new Press(mode.Id, "set", Said("mode/machine/concierge/ask"), mode.Version, work.Actors.Owner), Ct);
        new Casting(s.Path).Write("machine", [("concierge", new Casted("claude-code", "a1", "m", "high", "ask"))]);

        await Cast("claude-code/any", cast);
        Assert.Equal(new Casted("claude-code", "any", "m", "high", "ask"), Held());   // another account of the same agent: model, effort and mode stay
        Assert.Equal("work.setting.cast.holder.any", (await Shown(settings, Id)).Detail!.Words!.Key);
        await Cast("codex-acp/any", cast);
        Assert.Equal(new Casted("codex-acp", "any", null, null, "ask"), Held());   // another agent: its model and effort do not carry over, the mode does
    }

    /// <summary>Holds a pick on <c>spend.money</c> (owner) as the window's standing proposal and returns its card.</summary>
    static async Task<Row> Picked(IRowSource settings, string kind = "spend.money", string option = "owner")
    {
        var row = await Shown(settings, $"risk/{kind}");
        await settings.PressAsync(new Press(row.Id, "set", Said($"risk/{kind}/{option}"), row.Version), Ct);
        return await Shown(settings, "proposal/policy");
    }

    [Fact]
    public async Task The_starting_rows_are_written_out_and_the_owner_changes_or_deletes_each_a_path_row_is_its_own_entry_beside_the_pathless_class_and_every_pick_is_a_proposal_the_owner_accepts()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        async Task Accept() { var card = await Shown(settings, "proposal/policy"); await settings.PressAsync(new Press(card.Id, "accept", null, card.Version, work.Actors.Owner), Ct); }
        async Task Press(string id, string verb, JsonElement? said = null) { var row = await Shown(settings, id); await settings.PressAsync(new Press(id, verb, said, row.Version), Ct); await Accept(); }
        Class Publish() => work.Judge(new Act("quest.publish", "machine/ws/repo", "a", [])).Class;

        Assert.Equal(("none", "owner", "daoris.json\ndaoris.lock"), ((await Shown(settings, "risk/line.land")).Class, (await Shown(settings, "risk/line.land/paths")).Class, (await Shown(settings, "risk/line.land/paths/files")).Form!.Initial));
        await Press("risk/line.land/paths/files", "set", Said("canon/**\nsrc/**", "pattern"));   // the files of the path row: its old row cleared, the new one set
        Assert.Equal([Class.Owner, Class.None], [Landing(work, "src/a.cs"), Landing(work, "daoris.json")]);
        var written = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(s.Path, "risk.json")))!["rows"]!.AsArray().Select(r => (string)r!["kind"]!).Order().ToList();
        Assert.Equal(["line.land", "quest.publish"], written);   // the first write wrote out the starting rows

        await Press("risk/line.land", "set", Said("risk/line.land/role:supervisor"));   // the pathless class, beside the path row
        Assert.Equal([Class.Role, Class.Owner], [Landing(work, "x.cs"), Landing(work, "src/a.cs")]);
        await Press("risk/line.land/paths", "set", Said("risk/line.land/paths/none"));
        Assert.Equal(Class.None, Landing(work, "src/a.cs"));
        await Press("risk/line.land/paths", "clear");
        Assert.Equal(Class.Role, Landing(work, "src/a.cs"));

        Assert.Equal(Class.Role, Publish());
        await Press("risk/quest.publish", "clear");   // nothing is out of the owner's reach
        Assert.Equal(Class.None, Publish());
        var publish = await Shown(settings, "risk/quest.publish");
        Assert.Contains("risk/quest.publish/none", publish.Children);
        Assert.DoesNotContain("risk/quest.publish/role:panel", publish.Children);   // a panel answers a brainstorm, never an act
    }

    static Class Landing(Work work, string path) => work.Judge(new Act("line.land", "machine/ws/repo", "a", [path])).Class;

    [Fact]
    public async Task A_proposal_is_kept_in_the_log_so_a_restart_and_a_console_proposal_show_in_the_window_and_decline_closes_it()
    {
        using var s = new Scratch();
        using (var first = s.Work())
        {
            var settings = first.Rows.Single(r => r.Kind == "setting");
            await Picked(settings);
        }
        using var work = s.Work();
        var again = work.Rows.Single(r => r.Kind == "setting");
        var card = await Shown(again, "proposal/policy");
        Assert.Equal(RowState.NeedsYou, card.State);
        Assert.Null(card.Detail!.Words!.Args);   // its words carry no digest and no proposal id

        var declined = await again.PressAsync(new Press(card.Id, "decline", null, card.Version, work.Actors.Owner), Ct);
        Assert.Null(declined.Refusal);
        using var third = s.Work();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in third.Rows.Single(r => r.Kind == "setting").Watch(deadline.Token))
        {
            Assert.False(change is Upserted { Row.Id: "proposal/policy" });
            if (change is Upserted { Row.Id: "machine/turnMinutes" }) break;   // the snapshot's last row: no card came
        }

        await work.ProposeAsync([new RiskRow("release.start", "machine", "owner", null)], Ct);   // a console proposal
        var console = await Shown(third.Rows.Single(r => r.Kind == "setting"), "proposal/policy");
        Assert.Equal(RowState.NeedsYou, console.State);
    }

    [Fact]
    public async Task A_proposal_never_reverts_a_change_made_after_it_was_proposed()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var mine = await Picked(settings);   // the window holds: spend.money is the owner's
        var other = await work.ProposeAsync([new RiskRow("release.start", "machine", "owner", null)], Ct);   // the console proposes and accepts something else meanwhile
        await work.AcceptAsync(other.Id, other.Digest, work.Actors.Owner, Ct);

        var card = await Shown(settings, "proposal/policy");
        Assert.Equal(["proposal/policy/spend.money/machine"], card.Children);   // only the owner's pick is what the card changes
        await settings.PressAsync(new Press(card.Id, "accept", null, card.Version, work.Actors.Owner), Ct);

        Assert.Equal(Class.Owner, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);
        Assert.Equal(Class.Owner, work.Judge(new Act("release.start", "machine/ws/repo", "a", [])).Class);   // the console's change stands
    }

    [Fact]
    public async Task The_owners_always_keeps_one_rule_its_pattern_as_they_left_it_allowed_or_reviewed_ruled_from_memory_its_uses_written_without_waiting_and_Settings_lists_saves_and_removes_it()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), """{"roles":[{"role":"supervisor","place":"machine","agent":"stub","account":"any"}]}""");
        Verdict Asked(string command, string place = "machine/ws/repo") => work.Permit(new PermissionAct("builder", place, "line:l", [p => p == command || p.EndsWith(" *") && (command + " ").StartsWith(p[..^1])]));
        var questions = work.Rows.Single(r => r.Kind == "question");
        async Task<Row> Always(string verb, string pattern, params string[] suggested)
        {
            var id = await work.AskAsync(new Question("line:l:" + verb, "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
                { Place = "machine/ws/repo", ActKind = PermissionAct.Kind, Suggestion = new("builder", suggested is [] ? ["npm test *"] : suggested) }, Ct);
            var card = await Shown(questions, $"question/{id.Value}");
            Assert.Equal((suggested is [] ? "npm test *" : string.Join('\n', suggested), "pattern"), (card.Form!.Initial, card.Form.Field));   // the narrow suggestions, a line each, which the owner may widen
            Assert.Equal("work.refused.channel", (await questions.PressAsync(new Press(card.Id, verb, Said(pattern, "pattern"), card.Version, work.Holder()), Ct)).Refusal!.Key);   // the owner's channel alone
            Assert.Null((await questions.PressAsync(new Press(card.Id, verb, Said(pattern, "pattern"), card.Version, work.Actors.Owner), Ct)).Refusal);   // never refused
            Assert.Equal(Outcome.Pass, (await work.Answer(id)).Outcome);   // the ask that made it is allowed as a yes is
            return await Shown(questions, card.Id);
        }
        Assert.Equal("work.answer.broad", (await Always("always-room", "npm *")).Detail!.Words!.Key);   // an allow broader than any suggestion is said on the card
        Assert.NotEqual("work.answer.broad", (await Always("always-machine:supervisor", "npm test *")).Detail!.Words!.Key);
        await Always("always-repository", "", "make docs *", "make lint *");   // a compound's always: a rule a part, the suggestions kept where the field says none
        Assert.Equal((Class.None, Class.None), (Asked("make docs html").Class, Asked("make lint").Class));
        var many = await Shown(questions, "question/" + (await work.AskAsync(new Question("line:l:many", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
            { Place = "machine/ws/repo", ActKind = PermissionAct.Kind, Suggestion = new("builder", ["npm test *"]) }, Ct)).Value);
        var six = new Press(many.Id, "always-repository", Said("a\nb\nc\nd\ne\nf", "pattern"), many.Version, work.Actors.Owner);
        Assert.Equal("work.rule.refused.many", (await questions.PressAsync(six, Ct)).Refusal!.Key);   // never cut short in silence
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var settings = work.Rows.Single(r => r.Kind == "setting");
        async Task<Row> RuleOf(IAsyncEnumerator<RowChange> feed, string pattern)
        {
            while (await feed.MoveNextAsync()) if (feed.Current is Upserted { Row: { Kind: "rule" } r } && r.Form!.Initial == pattern) return r;
            throw new InvalidOperationException($"no rule {pattern}");
        }
        async Task<Row> Listed(string pattern) { await using var once = settings.Watch(deadline.Token).GetAsyncEnumerator(); return await RuleOf(once, pattern); }
        await using var feed = settings.Watch(deadline.Token).GetAsyncEnumerator();
        Assert.Equal("work.rule.unused", (await RuleOf(feed, "npm *")).Detail!.Words!.Key);   // as Settings is opened

        Assert.All(new[] { "npm run build", "npm ci" }, command => Assert.Equal(Class.None, Asked(command).Class));   // as the owner left it, at its room and below
        Assert.Equal((Class.Role, "supervisor"), Asked("npm test -- --watch=false") is var role ? (role.Class, role.Role) : default);   // both match: the stricter answer
        using (File.Open(System.IO.Path.Combine(s.Path, "risk.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(Class.None, Asked("npm run lint").Class);   // from memory: an ask reads no file while the record is as it was
        Assert.All(new[] { Asked("npm run build", "machine/else"), Asked("curl x") }, verdict => Assert.Equal(Class.Owner, verdict.Class));   // nothing matches here: the owner
        JsonNode Stored(string pattern = "npm *") => JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(s.Path, "risk.json")))!["rules"]!.AsArray().Single(r => (string)r!["pattern"]! == pattern)!;
        Assert.Equal(("builder", "machine/ws", "allow", work.Actors.Owner.Id, clock.Now, 0), ((string)Stored()["role"]!, (string)Stored()["place"]!, (string)Stored()["answer"]!, (string)Stored()["by"]!, (DateTimeOffset)Stored()["made"]!, (int)Stored()["uses"]!));
        clock.Now += TimeSpan.FromMinutes(1);
        using (new FileStore(s.Path).Lock("risk-write", TimeSpan.Zero))   // held elsewhere: the use is counted and its write waits for the next, never for the lock
            Assert.Equal(Class.None, await Task.Run(() => Asked("npm run docs").Class).WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, (int)Stored()["uses"]!);
        Asked("npm run lint");
        Assert.Equal((5, clock.Now), ((int)Stored()["uses"]!, (DateTimeOffset)Stored()["used"]!));   // the first use a minute past the last write writes them

        var rule = await RuleOf(feed, "npm *");   // a use never refreshes Settings: the written count does
        var title = rule.Title.Words!;   // as the card's always said it
        Assert.Equal(("work.rule.with", "npm *", clock.Now, false), (title.Key, title.Args!["pattern"], rule.Since, rule.Detail!.Words!.Args!.ContainsKey("used")));   // its label leads with its pattern; its last use is the row's time, which the window draws in local time
        Assert.Equal(("work.rule.allow", "work.rule.scope.place", "ws", "5", "actor.owner", "answer:owner,answer:role:supervisor,remove", true, "set"), (title.Parts!["answer"].Key, title.Parts["scope"].Key, title.Parts["scope"].Parts!["place"].Args!["name"],
            rule.Detail!.Words!.Args!["uses"], rule.Detail.Words.Parts!["by"].Key, string.Join(",", rule.Acts.Select(a => a.Verb)), rule.Acts.All(a => a.Confirm), rule.Form!.Send.Verb));   // its answer set to any other, held
        Assert.Equal(["work.rule.act.answers", "work.rule.act.answers", null], rule.Acts.Select(a => a.Menu?.Key));   // the other answers are one menu's items, Remove a button of its own
        Assert.Equal("work.rule.seed", (await Listed("Read {repo}/**")).Detail!.Words!.Parts!["by"].Key);   // the seeds are rules of the same list, Daoris's default
        Assert.Equal("work.refused.channel", (await settings.PressAsync(new Press(rule.Id, "set", Said("npm run *", "pattern"), rule.Version, work.Holder()), Ct)).Refusal!.Key);
        Assert.Equal("work.refused.field", (await settings.PressAsync(new Press(rule.Id, "set", Said(" ", "pattern"), rule.Version, work.Actors.Owner), Ct)).Refusal!.Key);   // a rule keeps some pattern
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "set", Said("npm run *", "pattern"), rule.Version, work.Actors.Owner), Ct)).Refusal);   // saved as edited
        Assert.Equal((Class.None, Class.Owner), (Asked("npm run lint").Class, Asked("npm ci").Class));
        rule = await Listed("npm run *");
        Assert.Equal("work.refused.channel", (await settings.PressAsync(new Press(rule.Id, "answer:owner", null, rule.Version, work.Holder()), Ct)).Refusal!.Key);
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "answer:owner", null, rule.Version, work.Actors.Owner), Ct)).Refusal);   // the owner's, with no hand in risk.json
        Assert.Equal(("owner", 6), ((string)Stored("npm run *")["answer"]!, (int)Stored("npm run *")["uses"]!));   // stored, its uses counted once: five written, one in memory
        Assert.Equal((Class.Owner, "machine/ws npm run *"), (Asked("npm run lint").Class, Asked("npm run lint").Rule));   // and the next ask follows it
        rule = await Listed("npm run *");
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "remove", null, rule.Version, work.Actors.Owner), Ct)).Refusal);
        Assert.Equal("no rule", Asked("npm run lint").Rule);
    }
}
