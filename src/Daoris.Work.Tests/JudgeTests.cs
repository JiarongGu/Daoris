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
        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);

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
        Assert.Equal(Class.Owner, Judged(work, "work.done", "machine"));
        Assert.Equal(1, Said(s, "risk.unreadable"));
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

        foreach (var channel in new[] { work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope()), Actor.Anonymous })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, channel, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, "0000", work.Actors.Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync("nope", proposal.Digest, work.Actors.Owner, Ct));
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
    [InlineData("null")]
    public void A_malformed_record_is_unreadable_and_never_an_exception(string text)
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), text);
        var work = s.Work();
        Assert.Equal(Class.Owner, Judged(work, "work.done"));
        Assert.Equal(1, Said(s, "risk.unreadable"));
    }

    [Fact]
    public void An_unreadable_record_never_falls_back_to_its_spare()
    {
        using var s = new Scratch();
        File.WriteAllText(Path.Combine(s.Path, "risk.json.spare"), """{"revision":1,"rows":[]}""");
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), "{ torn");
        Assert.Equal(Class.Owner, Judged(s.Work(), "work.done"));
        File.Delete(Path.Combine(s.Path, "risk.json"));
        Assert.Equal(Class.Owner, Judged(s.Work(), "work.done"));   // a spare without its record is not the record either
    }

    [Fact]
    public async Task An_exact_kind_beats_a_star_and_equal_precision_takes_the_stricter_class_whatever_the_order()
    {
        using var s = new Scratch();
        var work = s.Work();
        var proposal = await work.ProposeAsync(
        [
            new("work.done", "machine/a", "owner", null), new("*", "machine/a", "none", null),
            new("work.accept", "machine/b", "role", "supervisor"), new("work.accept", "machine/b", "none", null),
            new("line.land", "machine/c", "none", null), new("line.land", "machine/c", "role", "supervisor"),
        ], Ct);
        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);

        Assert.Equal(Class.Owner, Judged(work, "work.done", "machine/a"));
        Assert.Equal(Class.None, Judged(work, "remote.push", "machine/a"));
        Assert.Equal(Class.Role, Judged(work, "work.accept", "machine/b"));
        Assert.Equal(Class.Role, Judged(work, "line.land", "machine/c"));
    }

    [Fact]
    public async Task Accepting_recomputes_the_digest_from_the_rows_as_stored()
    {
        using var s = new Scratch();
        var work = s.Work();
        var proposal = await work.ProposeAsync([new("work.done", "machine", "owner", null)], Ct);
        var log = Path.Combine(s.Path, "policy.jsonl");
        File.WriteAllText(log, File.ReadAllText(log).Replace("\"class\":\"owner\"", "\"class\":\"none\""));

        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct));
        Assert.False(File.Exists(Path.Combine(s.Path, "risk.json")));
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
