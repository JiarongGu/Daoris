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
        Assert.Equal(("none", "work.setting.source.default"), (spend.Class, spend.Detail!.Words!.Key));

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
        Assert.Equal(("owner", "work.setting.source.record"), (now.Class, now.Detail!.Words!.Key));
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
}
