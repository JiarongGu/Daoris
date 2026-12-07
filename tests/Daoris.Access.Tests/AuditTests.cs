using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>The audit reads the gate's own records: a decision (an ask, a refusal, a held act) is one line with the rule that decided it and the session it was for, a rule made or removed is one too, and a plain allowed command is none.</summary>
public sealed class AuditTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    const string Repo = "machine/ws/repo";
    readonly Scratch s = new();
    readonly FakeClock clock = new();

    public void Dispose() => s.Dispose();

    [Fact]
    public async Task A_decision_is_one_audit_line_with_its_rule_and_its_session_a_rule_made_or_removed_is_one_too_newest_first_and_a_plain_allowed_command_is_none()
    {
        var gate = s.Policy(clock);
        var deny = new Rule("*", Call.Run, "rm *", Repo, null, Effect.Deny, null, default, "");
        await gate.SetAsync(deny, s.Root, Ct);
        await gate.SetAsync(new Rule("builder", Call.Run, "ls", Repo, null, Effect.Allow, null, default, ""), s.Root, Ct);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(Effect.Allow, gate.Decide(Call.Running("builder", Repo, "a", [p => p == "ls"], "s1")).Effect);   // a plain allow of a command: counted on its rule, never listed
        Assert.Equal(Effect.Deny, gate.Decide(Call.Running("builder", Repo, "a", [p => p == "rm *"], "s1")).Effect);
        clock.Now = clock.Now.AddMinutes(1);
        await gate.RemoveAsync("*", Call.Run, "rm *", Repo, null, s.Root, Ct);

        var (lines, total) = gate.Audit(100);

        Assert.Equal(4, total);
        Assert.Equal(["rule.removed", "decided", "rule.made", "rule.made"], lines.Select(l => l.Type));
        var decided = lines[1].Verdict!;
        Assert.Equal(("s1", Effect.Deny, Call.Run), (decided.Session, decided.Effect, decided.Act));
        Assert.Equal(Gate.IdOf(deny), Gate.IdOf(lines[0].Rule!));   // the id a rule's row stands under: the audit line's link to it
        Assert.Equal((1, 4), (gate.Audit(1).Newest.Count, gate.Audit(1).Total));   // the count of what is not shown
    }
}
