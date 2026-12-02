using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class JudgeTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static Class Judged(Work work, string kind, string place = "machine/ws/repo") => work.Judge(new Act(kind, place, "agent-1", [])).Class;

    [Theory]
    [InlineData("work.done", Class.None)]
    [InlineData("line.land", Class.None)]
    [InlineData("remote.push", Class.None)]
    [InlineData("anything.else", Class.Owner)]
    [InlineData("Work.Done", Class.Owner)]
    [InlineData("history.rewrite", Class.Owner)]
    [InlineData("data.delete", Class.Owner)]
    [InlineData("policy.change", Class.Owner)]
    [InlineData("quest.publish", Class.Role)]   // the supervisor's: agents review agents
    public void The_seed_with_nothing_configured(string kind, Class expected)
    {
        using var s = new Scratch();
        Assert.Equal(expected, Judged(s.Work(), kind));
    }

    [Fact]
    public async Task The_narrowest_place_wins_then_an_exact_kind_over_a_star_then_the_stricter_class_whatever_the_order_and_a_changed_record_is_read_at_once()
    {
        using var s = new Scratch();
        var work = s.Work();
        var proposal = await work.ProposeAsync(
        [
            new("spend.money", "machine", "owner", null),
            new("spend.money", "machine/ws", "role", "supervisor"),
            new("spend.money", "machine/ws/repo", "none", null),
            new("history.rewrite", "machine/ws/repo", "none", null),
            new("work.done", "machine/a", "owner", null), new("*", "machine/a", "none", null),
            new("work.accept", "machine/b", "role", "supervisor"), new("work.accept", "machine/b", "none", null),
            new("line.land", "machine/c", "none", null), new("line.land", "machine/c", "role", "supervisor"),
        ], Ct);
        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);

        Assert.Equal(Class.None, Judged(work, "spend.money", "machine/ws/repo"));
        var ws = work.Judge(new Act("spend.money", "machine/ws/other", "a", []));
        Assert.Equal((Class.Role, "supervisor"), (ws.Class, ws.Role));
        Assert.Equal(Class.Owner, Judged(work, "spend.money", "machine/else"));
        Assert.Equal(Class.None, Judged(work, "history.rewrite", "machine/ws/repo"));
        Assert.Equal(Class.Owner, Judged(work, "history.rewrite", "machine/ws/other"));   // the seed beyond the row's place
        Assert.Equal([Class.Owner, Class.None, Class.Role, Class.Role], new[] { ("work.done", "machine/a"), ("remote.push", "machine/a"), ("work.accept", "machine/b"), ("line.land", "machine/c") }.Select(k => Judged(work, k.Item1, k.Item2)));
    }

    [Fact]
    public async Task A_policy_change_is_accepted_only_through_the_owners_channel_naming_the_digest_of_the_rows_as_stored_the_policy_change_kind_is_fixed_and_a_verdict_given_to_a_hold_is_recorded()
    {
        using var s = new Scratch();
        var work = s.Work();
        Judged(work, "work.done");
        Judged(work, "data.delete");
        Assert.Equal(1, Said(s, "risk.judged"));   // a pass is not
        var proposal = await work.ProposeAsync([new("work.done", "machine", "owner", null)], Ct);

        foreach (var channel in new[] { work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope()), Actor.Anonymous })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, channel, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, "0000", work.Actors.Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync("nope", proposal.Digest, work.Actors.Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ProposeAsync([new("policy.change", "machine", "none", null)], Ct));
        var log = Path.Combine(s.Path, "policy.jsonl");
        var stored = File.ReadAllText(log);
        File.WriteAllText(log, stored.Replace("\"class\":\"owner\"", "\"class\":\"none\""));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct));   // the digest is the rows' as stored
        File.WriteAllText(log, stored);
        Assert.Equal(Class.None, Judged(work, "work.done"));

        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);
        Assert.Equal(Class.Owner, Judged(work, "work.done"));
    }

    [Theory]
    [InlineData("""{"revision":1,"rows":[null]}""")]
    [InlineData("""{"revision":1,"rows":[{"place":"machine","class":"none"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"work.done","place":"machine"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"work.done","place":"machine","class":"role"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"work.done","place":"machine","class":"sometimes"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"nonsense","place":"machine","class":"none"}]}""")]
    [InlineData("""{"revision":1,"rows":[],"allowed":[{"role":"build","place":"machine","tool":"Bash"}]}""")]   // a rule with no match
    [InlineData("null")]
    [InlineData("{ not json")]
    public void A_malformed_record_classes_every_act_owner_says_so_once_never_throws_and_never_falls_back_to_its_spare(string text)
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "risk.json.spare"), """{"revision":1,"rows":[]}""");
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), text);
        var work = s.Work();
        Assert.Equal(Class.Owner, Judged(work, "work.done"));
        Assert.Equal(Class.Owner, Judged(work, "line.land"));
        Assert.Equal(1, Said(s, "risk.unreadable"));
        File.Delete(Path.Combine(s.Path, "risk.json"));
        Assert.Equal(Class.Owner, Judged(s.Work(), "work.done"));   // a spare without its record is not the record either
    }

    static int Said(Scratch s, string type) =>
        File.ReadAllLines(Path.Combine(s.Path, "risk.jsonl")).Count(l => l.Contains($"\"type\":\"{type}\""));
}
