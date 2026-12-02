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

    static JsonElement Said(string value) => JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["value"] = value });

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
        var change = (await Shown(settings, Assert.Single(proposal.Children))).Title.Words!;   // each change a line of its own: the act and the class in the reader's language, no id
        Assert.Equal(("work.policy.change", "work.kind.spend.money", "work.setting.option.owner", null), (change.Key, change.Parts!["kind"].Key, change.Parts["value"].Key, change.Args));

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

    /// <summary>Holds a pick on <c>spend.money</c> (owner) as the window's standing proposal and returns its card.</summary>
    static async Task<Row> Picked(IRowSource settings, string kind = "spend.money", string option = "owner")
    {
        var row = await Shown(settings, $"risk/{kind}");
        await settings.PressAsync(new Press(row.Id, "set", Said($"risk/{kind}/{option}"), row.Version), Ct);
        return await Shown(settings, "proposal/policy");
    }

    [Fact]
    public async Task Only_the_classes_that_would_take_are_offered_and_the_record_beats_the_seed_at_equal_strictness()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var delete = await Shown(settings, "risk/data.delete");
        Assert.Equal(["risk/data.delete/owner"], delete.Children);   // nothing looser than the seed's owner takes
        Assert.Equal("work.refused.field", (await settings.PressAsync(new Press(delete.Id, "set", Said("risk/data.delete/none"), delete.Version), Ct)).Refusal!.Key);
        var unclassed = await Shown(settings, "risk/unclassed");
        Assert.DoesNotContain("risk/unclassed/none", unclassed.Children);   // the seed's role is stricter than none
        Assert.Contains("risk/unclassed/role:supervisor", unclassed.Children);   // a role of the same strictness takes, and the record wins there
        Assert.DoesNotContain("risk/unclassed/role:panel", unclassed.Children);   // a panel answers a brainstorm, never an act

        Assert.Equal("supervisor", Policy.Effective([new RiskRow("unclassed", "machine", "role", "supervisor")], "unclassed", "machine")!.Role);
    }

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
    public async Task The_owners_always_writes_one_rule_the_judge_applies_first_at_its_place_and_below_its_uses_kept_in_memory_until_a_minute_past_the_last_write_and_Settings_lists_and_removes_it()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var push = new Allowing("build", "Bash", "git push");
        Act At(string place, Allowing? allowing) => new("data.delete", place, "line:l", []) { Allowing = allowing };
        var id = await work.AskAsync(new Question("line:l", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l") { Place = "machine/ws/repo", ActKind = "data.delete", Allowing = push }, Ct);
        var questions = work.Rows.Single(r => r.Kind == "question");
        var card = await Shown(questions, $"question/{id.Value}");
        Assert.Null((await questions.PressAsync(new Press(card.Id, "always-room", null, card.Version, work.Actors.Owner), Ct)).Refusal);
        Assert.Equal(Outcome.Pass, (await work.Answer(id)).Outcome);   // the ask that made it is allowed as a yes is

        Assert.All(new[] { "machine/ws/repo", "machine/ws/other" }, place => Assert.Equal(Class.None, work.Judge(At(place, push)).Class));   // before the seed's owner: nobody is asked
        Assert.All(new[] { At("machine/else", push), At("machine/ws/repo", push with { Role = "reader" }), At("machine/ws/repo", push with { Match = "git pull" }), At("machine/ws/repo", null) },
            act => Assert.Equal(Class.Owner, work.Judge(act).Class));   // another place, role or match, or an ask with none (a compound command), is judged as before
        JsonNode Stored() => JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(s.Path, "risk.json")))!["allowed"]!.AsArray().Single()!;
        Assert.Equal(("build", "machine/ws", "Bash", "git push", work.Actors.Owner.Id, clock.Now, 0), ((string)Stored()["role"]!, (string)Stored()["place"]!, (string)Stored()["tool"]!, (string)Stored()["match"]!, (string)Stored()["by"]!, (DateTimeOffset)Stored()["made"]!, (int)Stored()["uses"]!));
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var group = await Shown(settings, "rules/build@machine/ws");
        var rule = await Shown(settings, Assert.Single(group.Children));
        Assert.Equal(("role.build", "ws", "git push", "2", "actor.owner", "remove", true), (group.Title.Words!.Parts!["role"].Key, group.Title.Words.Parts["place"].Args!["name"], rule.Title.Words!.Args!["match"], rule.Detail!.Words!.Args!["uses"], rule.Detail.Words.Parts!["by"].Key, rule.Acts.Single().Verb, rule.Acts.Single().Confirm));   // two uses within the minute, from memory
        clock.Now += TimeSpan.FromMinutes(1);
        work.Judge(At("machine/ws/repo", push));
        Assert.Equal((3, clock.Now), ((int)Stored()["uses"]!, (DateTimeOffset)Stored()["used"]!));   // the first use a minute past the last write writes them

        rule = await Shown(settings, rule.Id);
        Assert.Equal("work.refused.channel", (await settings.PressAsync(new Press(rule.Id, "remove", null, rule.Version, work.Holder()), Ct)).Refusal!.Key);
        Assert.Null((await settings.PressAsync(new Press(rule.Id, "remove", null, rule.Version, work.Actors.Owner), Ct)).Refusal);
        Assert.Equal(Class.Owner, work.Judge(At("machine/ws/repo", push)).Class);
    }
}
