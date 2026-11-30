using Xunit;

namespace Daoris.Work.Tests;

public class JudgeTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly Channel Owner = new(Door.OwnerKey, "owner");

    static Class Judged(Work work, string kind, string place = "machine/ws/repo") => work.Judge(new Act(kind, place, "agent-1", [])).Class;

    [Theory]
    [InlineData("work.done", Class.None)]
    [InlineData("line.land", Class.None)]
    [InlineData("remote.push", Class.None)]
    [InlineData("anything.else", Class.None)]
    [InlineData("history.rewrite", Class.Owner)]
    [InlineData("data.delete", Class.Owner)]
    [InlineData("policy.change", Class.Owner)]
    public void The_seed_with_nothing_configured(string kind, Class expected)
    {
        using var s = new Scratch();
        Assert.Equal(expected, Judged(s.Work(), kind));
    }

    [Fact]
    public async Task The_narrowest_place_wins_and_a_changed_record_is_read_at_once()
    {
        using var s = new Scratch();
        var work = s.Work();
        var proposal = await work.ProposeAsync(
        [
            new("spend.money", "machine", "owner", null),
            new("spend.money", "machine/ws", "role", "supervisor"),
            new("spend.money", "machine/ws/repo", "none", null),
            new("history.rewrite", "machine/ws/repo", "none", null),
        ], Ct);
        await work.AcceptAsync(proposal.Id, proposal.Digest, Owner, Ct);

        Assert.Equal(Class.None, Judged(work, "spend.money", "machine/ws/repo"));
        var ws = work.Judge(new Act("spend.money", "machine/ws/other", "a", []));
        Assert.Equal((Class.Role, "supervisor"), (ws.Class, ws.Role));
        Assert.Equal(Class.Owner, Judged(work, "spend.money", "machine/else"));
        Assert.Equal(Class.None, Judged(work, "history.rewrite", "machine/ws/repo"));
        Assert.Equal(Class.Owner, Judged(work, "history.rewrite", "machine/ws/other"));   // the seed beyond the row's place
    }

    [Fact]
    public void An_unreadable_record_classes_every_act_owner_and_says_so_once_and_an_unknown_class_reads_owner()
    {
        using var s = new Scratch();
        var work = s.Work();
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), "{ not json");

        Assert.Equal(Class.Owner, Judged(work, "work.done"));
        Assert.Equal(Class.Owner, Judged(work, "line.land"));
        Assert.Equal(1, Said(s, "risk.unreadable"));

        File.WriteAllText(Path.Combine(s.Path, "risk.json"), """{"revision":3,"rows":[{"kind":"work.done","place":"machine","class":"sometimes"}]}""");
        var verdict = work.Judge(new Act("work.done", "machine", "a", []));
        Assert.Equal(Class.Owner, verdict.Class);
        Assert.Contains("3", verdict.Reason);
    }

    [Fact]
    public void Each_verdict_given_to_a_hold_is_recorded_and_a_pass_is_not()
    {
        using var s = new Scratch();
        var work = s.Work();
        Judged(work, "work.done");
        Judged(work, "data.delete");
        Assert.Equal(1, Said(s, "risk.judged"));
    }

    [Fact]
    public async Task A_policy_change_is_accepted_only_through_the_owners_channel_naming_the_proposals_digest()
    {
        using var s = new Scratch();
        var work = s.Work();
        var proposal = await work.ProposeAsync([new("work.done", "machine", "owner", null)], Ct);

        foreach (var channel in new Channel[] { new(Door.SessionKey, "agent-1"), new(Door.SessionKey, "owner") })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, channel, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, "0000", Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync("nope", proposal.Digest, Owner, Ct));
        Assert.Equal(Class.None, Judged(work, "work.done"));

        await work.AcceptAsync(proposal.Id, proposal.Digest, Owner, Ct);
        Assert.Equal(Class.Owner, Judged(work, "work.done"));
    }

    [Fact]
    public async Task The_policy_change_kind_is_fixed()
    {
        using var s = new Scratch();
        await Assert.ThrowsAsync<WorkRefusedException>(() => s.Work().ProposeAsync([new("policy.change", "machine", "none", null)], Ct));
    }

    static int Said(Scratch s, string type) =>
        File.ReadAllLines(Path.Combine(s.Path, "risk.jsonl")).Count(l => l.Contains($"\"type\":\"{type}\""));
}
