using System.Text.Json;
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
    public async Task A_policy_change_is_a_proposal_that_only_the_owners_channel_accepts()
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

        var agent = work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
        var refused = await settings.PressAsync(new Press(proposal.Id, "accept", null, proposal.Version, agent), Ct);
        Assert.Equal("work.refused.channel", refused.Refusal!.Key);
        Assert.Equal(Class.None, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);

        var accepted = await settings.PressAsync(new Press(proposal.Id, "accept", null, proposal.Version, work.Actors.Owner), Ct);
        Assert.NotNull(accepted.Row);
        Assert.Equal(Class.Owner, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);
        var now = await Shown(settings, "risk/spend.money");
        Assert.Equal(("owner", "work.setting.risk.source.record"), (now.Class, now.Detail!.Words!.Key));
    }

    [Fact]
    public async Task A_machine_setting_is_set_and_cleared_and_says_where_its_value_comes_from()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var vacancy = await Shown(settings, "machine/vacancyHours");
        Assert.Equal(("24", "work.setting.source.default", 0), (vacancy.Class, vacancy.Detail!.Words!.Key, vacancy.Acts.Count));

        var set = await settings.PressAsync(new Press(vacancy.Id, "set", Said("6"), vacancy.Version), Ct);
        Assert.Equal(("6", "work.setting.source.file", "clear"), (set.Row!.Class, set.Row.Detail!.Words!.Key, set.Row.Acts.Single().Verb));
        Assert.Equal(6, new Casting(s.Path).Read().VacancyHours);
        Assert.Equal("work.setting.refused.number", (await settings.PressAsync(new Press(vacancy.Id, "set", Said("-1"), null), Ct)).Refusal!.Key);

        var cleared = await settings.PressAsync(new Press(vacancy.Id, "clear", null, null), Ct);
        Assert.Equal(("24", "work.setting.source.default", 0), (cleared.Row!.Class, cleared.Row.Detail!.Words!.Key, cleared.Row.Acts.Count));
        Assert.Equal(Casting.DefaultVacancyHours, new Casting(s.Path).Read().VacancyHours);
    }

    /// <summary>Holds a pick on <c>spend.money</c> (owner) as the window's standing proposal and returns its card.</summary>
    static async Task<Row> Picked(IRowSource settings, string kind = "spend.money", string option = "owner")
    {
        var row = await Shown(settings, $"risk/{kind}");
        await settings.PressAsync(new Press(row.Id, "set", Said($"risk/{kind}/{option}"), row.Version), Ct);
        return await Shown(settings, "proposal/policy");
    }

    [Fact]
    public async Task Accept_is_bound_to_the_card_the_owner_saw_so_a_press_without_its_version_is_refused()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var card = await Picked(settings);

        Assert.Equal("work.refused.version", (await settings.PressAsync(new Press(card.Id, "accept", null, null, work.Actors.Owner), Ct)).Refusal!.Key);
        Assert.Equal(Class.None, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);
        Assert.NotNull((await settings.PressAsync(new Press(card.Id, "accept", null, card.Version, work.Actors.Owner), Ct)).Row);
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

        Assert.Equal("supervisor", Policy.Effective([new RiskRow("unclassed", "machine", "role", "supervisor")], "unclassed", "machine")!.Role);
    }

    [Fact]
    public async Task A_proposal_card_lists_each_change_in_words_the_reader_translates_with_no_id()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");

        var card = await Picked(settings);

        var change = await Shown(settings, Assert.Single(card.Children));
        Assert.Equal(Shape.Line, change.Shape);
        var words = change.Title.Words!;
        Assert.Equal("work.policy.change", words.Key);
        Assert.Equal(("work.kind.spend.money", "work.setting.option.owner"), (words.Parts!["kind"].Key, words.Parts["value"].Key));   // one level of parts: the act and the class are said in the reader's language
        Assert.Null(words.Args);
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
        Assert.Contains("spend.money", card.Detail!.Words!.Args!["changes"]);
        Assert.DoesNotContain("release.start", card.Detail.Words.Args["changes"]);   // only the owner's pick is what the card changes
        await settings.PressAsync(new Press(card.Id, "accept", null, card.Version, work.Actors.Owner), Ct);

        Assert.Equal(Class.Owner, work.Judge(new Act("spend.money", "machine/ws/repo", "a", [])).Class);
        Assert.Equal(Class.Owner, work.Judge(new Act("release.start", "machine/ws/repo", "a", [])).Class);   // the console's change stands
    }

    [Fact]
    public async Task A_machine_setting_takes_only_a_number_within_its_bounds_and_a_file_beyond_them_reads_as_the_default()
    {
        using var s = new Scratch();
        using var work = s.Work();
        var settings = work.Rows.Single(r => r.Kind == "setting");
        var vacancy = await Shown(settings, "machine/vacancyHours");
        Assert.Equal("work.setting.refused.number", (await settings.PressAsync(new Press(vacancy.Id, "set", Said("1e9"), vacancy.Version), Ct)).Refusal!.Key);
        Assert.Equal("work.setting.refused.number", (await settings.PressAsync(new Press(vacancy.Id, "set", Said("721"), vacancy.Version), Ct)).Refusal!.Key);
        var turn = await Shown(settings, "machine/turnMinutes");
        Assert.Equal("work.setting.refused.number", (await settings.PressAsync(new Press(turn.Id, "set", Said("0"), turn.Version), Ct)).Refusal!.Key);

        File.WriteAllText(System.IO.Path.Combine(s.Path, "casting.json"), "{\"roles\":[],\"vacancyHours\":1e9,\"turnMinutes\":1e9}");
        var table = new Casting(s.Path).Read();
        Assert.Equal((Casting.DefaultVacancyHours, Casting.DefaultTurnMinutes), (table.VacancyHours, table.TurnMinutes));
    }
}
