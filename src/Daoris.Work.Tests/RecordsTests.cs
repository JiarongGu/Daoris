using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>The records of what was decided: a rule is an entry with its newest-first order and its use, and the audit is one line a decision (an ask answered, a refusal, a rule made), the one that made a rule holding its way to it.</summary>
public class RecordsTests
{
    static readonly CancellationToken Ct = CancellationToken.None;
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static ActAsk Closing(string repo) => new(Acts.Close, new RepoId(repo), "The Daoris assistant asks to close a session", "stub", TimeSpan.FromMinutes(5), "close line main");

    static async Task<Row> Waiting(IRowSource questions)
    {
        using var deadline = new CancellationTokenSource(Guard);
        await foreach (var change in questions.Watch(deadline.Token))
            if (change is Upserted { Row: { Shape: Shape.Card, State: RowState.NeedsYou } r }) return r;
        throw new InvalidOperationException("no card");
    }

    [Fact]
    public async Task A_never_makes_a_rule_and_the_rule_is_an_entry_made_now_and_not_a_seed_while_a_starting_rule_is_one()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var questions = work.Rows.Single(r => r.Kind == "question");
        var id = await work.AskRun(new Question("line:l:never", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
            { Place = "machine/ws/repo", ActKind = Call.Run, Suggestion = new("builder", ["npm publish *"]) }, Ct);
        var card = await Waiting(questions);
        clock.Now = clock.Now.AddMinutes(5);
        Assert.Null((await questions.PressAsync(new Press(card.Id, "never-repository", null, card.Version, work.Actors.Root), Ct)).Refusal);

        var rule = Assert.Single(work.Access.Standing().Rules, r => r.Effect == Effect.Deny);
        var settings = work.Rows.Single(r => r.Kind == "setting");
        using var deadline = new CancellationTokenSource(Guard);
        var seen = new Dictionary<string, Row>();
        await foreach (var change in settings.Watch(deadline.Token))
        {
            if (change is Upserted u) seen[u.Row.Id] = u.Row;
            if (seen.ContainsKey(Gate.IdOf(rule)) && seen.Values.Any(r => r.Kind == "rule" && r.Figures?.GetValueOrDefault("seed") == 1)) break;
        }
        var entry = seen[Gate.IdOf(rule)];
        Assert.Equal((Shape.Entry, "fold quiet", "risk", 0L), (entry.Shape, entry.Class, entry.Subject, entry.Figures!.GetValueOrDefault("seed")));
        Assert.Equal(rule.Made.ToUnixTimeMilliseconds(), entry.Figures!["made"]);   // the order of *Rules you made*
        Assert.Equal(["remove"], entry.Acts.Select(a => a.Verb).Where(v => v == "remove"));   // the one undo is the rule's own held *Remove*
    }

    [Fact]
    public async Task A_decision_is_one_audit_line_with_its_rule_and_its_session_an_ask_says_how_it_was_answered_and_a_rule_made_is_one_too()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var by = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));
        var questions = work.Rows.Single(r => r.Kind == "question");
        var denied = new Rule("assistant", Acts.Close, null, "machine/z", null, Effect.Deny, null, default, "");
        await work.Access.SetAsync(denied, work.Actors.Root, Ct);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(Outcome.Refused, (await work.ActAsync(Closing("z"), by, Ct)).Outcome);
        clock.Now = clock.Now.AddMinutes(1);
        var asked = work.ActAsync(Closing("r"), by, Ct);
        var card = await Waiting(questions);
        Assert.Null((await questions.PressAsync(new Press(card.Id, "yes", null, card.Version, work.Actors.Root), Ct)).Refusal);
        Assert.Equal(Outcome.Pass, (await asked.WaitAsync(Guard)).Outcome);

        var rows = await Rows.Of(work, "decided", 7);   // the note, the three lines, the ask's question, and the two rules that decided and were made
        var lines = rows.Values.Where(r => r.Kind == "decided").OrderByDescending(r => r.Since).ToList();

        Assert.Equal(3, lines.Count);
        var (ask, refusal, made) = (lines[0], lines[1], lines[2]);
        Assert.All(lines, l => Assert.Equal((Shape.Entry, "fold quiet", "audit"), (l.Shape, l.Class, l.Subject)));   // a decision is no session that stopped: its outcome says what happened, no state word
        Assert.Equal(("session/s-desk0001", RowState.Done, "work.audit.yes"), (ask.Opens, ask.State, ask.WaitsOn!.Words!.Key));   // the ask's outcome is joined from its question
        Assert.Equal((RowState.Stopped, "work.audit.denied"), (refusal.State, refusal.WaitsOn!.Words!.Key));
        var rule = rows[refusal.Children.Single(c => c.EndsWith("/rule", StringComparison.Ordinal))];
        Assert.Equal(("settings/risk", Gate.IdOf(denied)), (rule.Opens, rule.Subject));   // *See the rule*: where it is undone
        Assert.Equal("work.audit.made", made.WaitsOn!.Words!.Key);
    }

    [Fact]
    public async Task A_from_now_on_answer_is_an_audit_line_that_says_it_made_a_rule_and_holds_See_the_rule_which_opens_permissions_at_that_rule()
    {
        using var s = new Scratch();
        using var work = s.Work(new FakeClock());
        var by = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));
        var questions = work.Rows.Single(r => r.Kind == "question");
        var asked = work.ActAsync(Closing("r"), by, Ct);
        var card = await Waiting(questions);
        Assert.Null((await questions.PressAsync(new Press(card.Id, "always-repository", null, card.Version, work.Actors.Root), Ct)).Refusal);
        Assert.Equal(Outcome.Pass, (await asked.WaitAsync(Guard)).Outcome);
        var made = Gate.IdOf(Assert.Single(work.Access.Standing().Rules, r => (r.Act, r.Effect) == (Acts.Close, Effect.Allow)));

        using var deadline = new CancellationTokenSource(Guard);
        var seen = new Dictionary<string, Row>();
        Row? ask = null;
        await foreach (var change in work.Rows.Single(r => r.Kind == "decided").Watch(deadline.Token))
        {
            if (change is Upserted u) seen[u.Row.Id] = u.Row;
            ask = seen.Values.FirstOrDefault(r => r.Kind == "decided" && r.Opens == "session/s-desk0001");
            if (ask is not null && ask.Children.All(seen.ContainsKey)) break;
        }

        Assert.Equal(("fold quiet", "work.audit.always"), (ask!.Class, ask.WaitsOn!.Words!.Key));   // not "once": the answer made a rule
        var see = seen[ask.Children.Single(c => c.EndsWith("/rule", StringComparison.Ordinal))];
        Assert.Equal(("work.audit.rule", "settings/risk", made), (see.Title.Words!.Key, see.Opens, see.Subject));   // *See the rule*: Permissions, opened at the rule this answer made
    }
}
