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
    [InlineData("anything.else", Class.Owner)]
    [InlineData("Work.Done", Class.Owner)]
    [InlineData("data.delete", Class.Owner)]   // a command's kind no longer: commands are the ruler's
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
            new("quest.publish", "machine/ws/repo", "none", null),
            new("work.done", "machine/a", "owner", null), new("*", "machine/a", "none", null),
            new("work.accept", "machine/b", "role", "supervisor"), new("work.accept", "machine/b", "none", null),
            new("line.land", "machine/c", "none", null), new("line.land", "machine/c", "role", "supervisor"),
        ], Ct);
        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);

        Assert.Equal(Class.None, Judged(work, "spend.money", "machine/ws/repo"));
        var ws = work.Judge(new Act("spend.money", "machine/ws/other", "a", []));
        Assert.Equal((Class.Role, "supervisor"), (ws.Class, ws.Role));
        Assert.Equal(Class.Owner, Judged(work, "spend.money", "machine/else"));
        Assert.Equal(Class.None, Judged(work, "quest.publish", "machine/ws/repo"));
        Assert.Equal(Class.Role, Judged(work, "quest.publish", "machine/ws/other"));   // the seed beyond the row's place
        Assert.Equal([Class.Owner, Class.None, Class.Role, Class.Role], new[] { ("work.done", "machine/a"), ("release.start", "machine/a"), ("work.accept", "machine/b"), ("line.land", "machine/c") }.Select(k => Judged(work, k.Item1, k.Item2)));
    }

    [Fact]
    public async Task A_row_with_paths_applies_only_to_an_act_naming_one_a_matching_one_beats_a_pathless_one_at_its_place_a_console_proposal_keeps_the_other_rows_and_a_bad_glob_fails_closed()
    {
        using var s = new Scratch();
        var work = s.Work();
        Class Land(params string[] paths) => work.Judge(new Act("line.land", "machine/ws/repo", "a", paths)).Class;
        async Task Set(params RiskRow[] rows) { var p = await work.ProposeAsync(rows, Ct); await work.AcceptAsync(p.Id, p.Digest, work.Actors.Owner, Ct); }

        Assert.Equal([Class.Owner, Class.Owner, Class.None, Class.None, Class.None], [Land("daoris.json"), Land("a.cs", "daoris.lock"), Land("a.cs"), Land("x/daoris.json"), Land()]);   // the starting row
        Assert.Equal(Class.Role, work.Judge(new Act("quest.publish", "machine/ws/repo", "a", [])).Class);   // and the other, in the same list

        await Set(new RiskRow("line.land", "machine", "role", "supervisor"));   // a pathless row beside the path row: both stand at the machine
        Assert.Equal([Class.Owner, Class.Role, Class.Role], [Land("daoris.json"), Land("a.cs"), Land()]);   // the matching path row wins, whatever its class
        await Set(new RiskRow("release.start", "machine", "owner", null));   // a console proposal changes its own row alone
        Assert.Equal([Class.Owner, Class.Role, Class.Owner], [Land("daoris.json"), Land("a.cs"), work.Judge(new Act("release.start", "machine/ws/repo", "a", [])).Class]);
        await Set(new RiskRow("line.land", "machine/ws/repo", "none", null));   // a narrower place's pathless row is the owner's explicit choice and wins
        Assert.Equal([Class.None, Class.None], [Land("daoris.json"), Land("a.cs")]);

        await Set(new RiskRow("line.land", "machine", "owner", null, [".\\canon\\**","*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b"]));   // paths are made forward-slashed and without a leading ./
        await Set(new RiskRow("line.land", "machine/ws/repo", "owner", null, ["*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b"]));
        Assert.Equal(Class.Owner, Land(new string('a', 60)));   // a glob that overruns its time applies, as Patterns' do
        Assert.Equal(Class.Owner, work.Judge(new Act("line.land", "machine/other", "a", ["canon/x.md"])).Class);
        await Set(new RiskRow("line.land", "machine/other", "none", null, ["*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b"])); Assert.Equal(Class.Owner, work.Judge(new Act("line.land", "machine/other", "a", [new string('a', 60)])).Class);   // a none row whose glob overruns does not apply: what cannot be read is not a loosening
        var refused = await Assert.ThrowsAsync<WorkRefusedException>(() => work.ProposeAsync([new RiskRow("work.done", "machine", "owner", null, ["a"])], Ct));
        Assert.Equal("work.refused.paths", refused.Reason.Key);   // only a landing's row carries paths
    }

    [Fact]
    public async Task A_console_proposal_clears_a_row_by_the_word_clear_in_the_class_place_so_a_row_only_the_console_could_make_can_be_removed()
    {
        using var s = new Scratch();
        var work = s.Work();
        async Task Set(RiskRow row) { var p = await work.ProposeAsync([row], Ct); await work.AcceptAsync(p.Id, p.Digest, work.Actors.Owner, Ct); }
        Class Land() => work.Judge(new Act("line.land", "machine/ws/repo", "a", ["daoris.json"])).Class;

        await Set(new RiskRow("line.land", "machine/ws/repo", "none", null));
        Assert.Equal(Class.None, Land());   // it beats the starting row for that repository
        await Set(new RiskRow("line.land", "machine/ws/repo", "clear", null));
        Assert.Equal(Class.Owner, Land());   // gone, and the starting row stands again
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ProposeAsync([new RiskRow("nonsense", "machine", "clear", null)], Ct));
    }

    [Fact]
    public async Task A_policy_change_is_accepted_only_through_the_owners_channel_naming_the_digest_of_the_rows_as_stored_the_policy_change_kind_is_fixed_and_a_verdict_given_to_a_hold_is_recorded_once_until_it_changes()
    {
        using var s = new Scratch();
        var work = s.Work();
        Judged(work, "work.done");
        Judged(work, "quest.publish");
        Assert.Equal(1, Said(s, "risk.judged"));   // a pass is not
        var proposal = await work.ProposeAsync([new("work.done", "machine", "owner", null), new("quest.publish", "machine", "owner", null)], Ct);

        foreach (var channel in new[] { work.Actors.Mint(ActorKind.Agent, null, false, new ActorScope()), Actor.Anonymous })
            await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, channel, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, "0000", work.Actors.Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync("nope", proposal.Digest, work.Actors.Owner, Ct));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.ProposeAsync([new("policy.change", "machine", "none", null)], Ct));
        var log = Path.Combine(s.Path, "policy.jsonl");
        var stored = File.ReadAllText(log);
        File.WriteAllText(log, stored.Replace("\"class\":\"owner\"", "\"class\":\"none\""));
        await Assert.ThrowsAsync<WorkRefusedException>(() => work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct));   // the digest is the rows' as stored
        Assert.False(File.Exists(Path.Combine(s.Path, "risk.json")));
        File.WriteAllText(log, stored);
        Assert.Equal(Class.None, Judged(work, "work.done"));

        await work.AcceptAsync(proposal.Id, proposal.Digest, work.Actors.Owner, Ct);
        Assert.Equal(Class.Owner, Judged(work, "work.done"));
        Judged(work, "quest.publish"); Judged(work, "quest.publish"); Judged(work, "work.done");
        Assert.Equal(3, Said(s, "risk.judged"));   // the role's, then the owner's for each act: a repeat of one verdict adds nothing, a changed one does
    }

    [Theory]
    [InlineData("""{"revision":1,"rows":[null]}""")]
    [InlineData("""{"revision":1,"rows":[{"place":"machine","class":"none"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"work.done","place":"machine"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"work.done","place":"machine","class":"role"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"work.done","place":"machine","class":"sometimes"}]}""")]
    [InlineData("""{"revision":1,"rows":[{"kind":"nonsense","place":"machine","class":"none"}]}""")]
    [InlineData("""{"revision":1,"rows":[],"rules":[{"role":"builder","place":"machine","pattern":"npm test *","answer":"sometimes","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // a rule of no known answer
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
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), """{"revision":2,"rows":[]}""");
        Assert.Equal(Class.None, Judged(work, "work.done"));   // mended by hand: read at once
        File.Delete(Path.Combine(s.Path, "risk.json"));
        Assert.Equal(Class.Owner, Judged(s.Work(), "work.done"));   // a spare without its record is not the record either
    }

    [Fact]
    public void The_one_ruler_answers_each_part_of_a_permission_ask_by_its_strictest_matching_rule_at_its_place_or_above_the_strictest_part_deciding_and_the_owner_where_any_part_has_none()
    {
        using var s = new Scratch();
        var work = s.Work();
        Verdict Asked(string place, params string[][] parts) => work.Permit(new PermissionAct("builder", place, "line:l", [.. parts.Select(m => (Func<string, bool>)(p => m.Contains(p)))]));
        Assert.Equal(Class.None, Asked("machine/ws/repo", ["Read {repo}/**"]).Class);   // a home's seeds allow the file tools inside the copy
        string[] shell = ["Grep", "Glob", "ls", "ls {repo}/**", "dir", "git status * !--output* !--no-index", "git log * !--output* !--no-index"];
        Assert.Equal(Class.Owner, Asked("machine/ws/repo", shell).Class);   // and no shell, nor a search naming no place
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), System.Text.Json.JsonSerializer.Serialize(new { revision = 1, rows = Array.Empty<object>(), rules = new[] { ("machine", "npm *", "allow"),
            ("machine/ws", "npm publish *", "role:supervisor"), ("machine/ws/repo", "npm publish --tag x", "owner") }.Select(r => new { role = "builder", place = r.Item1, pattern = r.Item2, answer = r.Item3, made = DateTimeOffset.UnixEpoch, by = "owner" }) }));

        Assert.Equal(Class.None, Asked("machine/ws/repo", ["npm *"]).Class);
        Assert.Equal((Class.Role, "supervisor"), Asked("machine/ws/repo", ["npm *", "npm publish *"]) is var role ? (role.Class, role.Role) : default);   // the stricter answer wins
        Assert.Equal(Class.Owner, Asked("machine/ws/repo", ["npm *", "npm publish *", "npm publish --tag x"]).Class);
        Assert.Equal(Class.None, Asked("machine/other", ["npm *", "npm publish *"]).Class);   // a rule holds at its place and below
        Assert.Equal(Class.Role, Asked("machine/ws/repo", ["npm *"], ["npm *", "npm publish *"]).Class);   // a compound: every part ruled, the strictest part decides
        Assert.All(new[] { Asked("machine/ws/repo", ["npm *"], []), Asked("machine/ws/repo"), Asked("machine/ws/repo", ["Read {repo}/**"]) }, verdict => Assert.Equal(Class.Owner, verdict.Class));   // a part no rule matches, an ask that could not be lowered, the seeds the written rules replaced: the owner's
        Assert.Equal(Class.Owner, work.Permit(new PermissionAct("reader", "machine/ws/repo", "line:l", [_ => true])).Class);   // a rule is its role's
    }

    static int Said(Scratch s, string type) =>
        File.ReadAllLines(Path.Combine(s.Path, "risk.jsonl")).Count(l => l.Contains($"\"type\":\"{type}\""));
}
