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
            { Place = "machine/ws/repo", ActKind = Act.Run, Suggestion = new("builder", ["npm publish *"]) }, Ct);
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
        Assert.Equal(("rule.see", "settings/risk", made), (see.Title.Words!.Key, see.Opens, see.Subject));   // *See the rule*: Permissions, opened at the rule this answer made
    }

    static Rule Closes(string place) => new("assistant", Acts.Close, null, place, null, Effect.Deny, null, default, "");

    [Fact]
    public async Task A_decision_returns_while_the_audit_is_still_being_built_and_a_watcher_sees_it_after()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var by = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));
        await work.Access.SetAsync(Closes("machine/z"), work.Actors.Root, Ct);
        using var deadline = new CancellationTokenSource(Guard);
        var building = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim(true);
        // Only this audit's question source is slow. The initial snapshot reads it normally.
        var audit = new AuditRows(work.Access, clock, work.Actors.Describe, _ => null, () =>
        {
            if (!release.IsSet) building.TrySetResult();
            release.Wait(deadline.Token);
            return [];
        }, id => id == work.Actors.Root.Id);
        await using var watch = audit.Source.Watch(deadline.Token).GetAsyncEnumerator(deadline.Token);
        Assert.True(await watch.MoveNextAsync());
        release.Reset();
        work.Access.Judged += audit.Poke;
        try
        {
            var decision = Task.Run(() => work.ActAsync(Closing("z"), by, deadline.Token));
            await building.Task.WaitAsync(deadline.Token);
            Assert.Equal(Outcome.Refused, (await decision.WaitAsync(deadline.Token)).Outcome);
        }
        finally { release.Set(); work.Access.Judged -= audit.Poke; }
        while (await watch.MoveNextAsync())
            if (watch.Current is Upserted { Row: { Kind: "decided" } line } && line.WaitsOn?.Words?.Key == "work.audit.denied") return;   // built afterwards, off the deciding thread
        Assert.Fail("the audit never showed the refusal");
    }

    [Fact]
    public async Task An_audit_line_is_titled_by_the_first_line_of_what_was_asked_cut_with_an_ellipsis_and_its_well_is_bound_as_a_card_bounds_its_evidence()
    {
        using var s = new Scratch();
        using var work = s.Work(new FakeClock());
        var by = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));
        await work.Access.SetAsync(Closes("machine/z"), work.Actors.Root, Ct);
        var paths = Enumerable.Range(0, 10_000).Select(i => $"src/a-long-folder-name/file{i}.cs").ToList();   // joined, past a card's bound
        Assert.Equal(Outcome.Refused, (await work.ActAsync(Closing("z") with { Paths = paths }, by, Ct)).Outcome);
        var asked = work.ActAsync(Closing("r") with { Evidence = $"git commit -m \"{new string('x', 300)}\"\nthe second line" }, by, Ct);
        var card = await Waiting(work.Rows.Single(r => r.Kind == "question"));

        var rows = await Rows.Of(work, "decided", 8);   // the note; the refusal, its well and its rule; the ask and its well; the rule made and its link
        var (ask, refusal) = (rows.Values.Single(r => r.WaitsOn?.Words?.Key == "work.audit.open"), rows.Values.Single(r => r.WaitsOn?.Words?.Key == "work.audit.denied"));
        foreach (var title in new[] { ask.Title.Authored!, refusal.Title.Authored! })
            Assert.True(title.EndsWith('…') && title.Length <= 81 && !title.Contains("second line", StringComparison.Ordinal), title);   // a line says the first line, cut
        Assert.StartsWith("git commit -m \"xxx", ask.Title.Authored);
        Assert.Equal(Question.EvidenceCap, rows[$"{refusal.Id}/what"].Title.Authored!.Length);   // the well holds what a card would, no more
        Assert.Contains("the second line", rows[$"{ask.Id}/what"].Title.Authored);
        Assert.Null((await work.Rows.Single(r => r.Kind == "question").PressAsync(new Press(card.Id, "no", null, card.Version, work.Actors.Root), Ct)).Refusal);
        await asked.WaitAsync(Guard);
    }

    [Fact]
    public async Task An_audit_built_over_three_asks_gives_each_line_the_answer_of_its_own_question_and_says_read_at_the_build()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var by = work.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Session: "s-desk0001"));
        var questions = work.Rows.Single(r => r.Kind == "question");
        foreach (var repo in new[] { "a", "b", "c" })
        {
            var asked = work.ActAsync(Closing(repo), by, Ct);
            var card = await Waiting(questions);
            Assert.Null((await questions.PressAsync(new Press(card.Id, "no", null, card.Version, work.Actors.Root), Ct)).Refusal);
            await asked.WaitAsync(Guard);
        }
        clock.Now = clock.Now.AddHours(3);   // the audit is built a while after the process began

        await work.Access.SetAsync(Closes("machine/z"), work.Actors.Root, Ct);   // a write builds it again
        using var deadline = new CancellationTokenSource(Guard);
        var rows = new Dictionary<string, Row>();
        await foreach (var change in work.Rows.Single(r => r.Kind == "decided").Watch(deadline.Token))
        {
            if (change is Upserted u) rows[u.Row.Id] = u.Row;
            if (rows.Count >= 9 && rows["audit/note"].Evidence.AsOf == clock.Now) break;   // the note, the three asks and their wells, the rule made and its link
        }

        Assert.Equal(3, rows.Values.Count(r => r.Opens == "session/s-desk0001" && r.WaitsOn?.Words?.Key == "work.audit.no"));   // each ask is joined to its own question

        // A later decision sends its own line and the note, never again the earlier lines' parts: they are as of their decisions.
        var wells = rows.Values.Where(r => r.Id.EndsWith("/what", StringComparison.Ordinal)).ToDictionary(r => r.Id, r => r.Version);
        clock.Now = clock.Now.AddHours(1);
        await work.Access.SetAsync(Closes("machine/y"), work.Actors.Root, Ct);
        using var later = new CancellationTokenSource(Guard);
        var after = new Dictionary<string, Row>();
        await foreach (var change in work.Rows.Single(r => r.Kind == "decided").Watch(later.Token))
        {
            if (change is Upserted u) after[u.Row.Id] = u.Row;
            if (after.TryGetValue("audit/note", out var note) && note.Evidence.AsOf == clock.Now && wells.Keys.All(after.ContainsKey)) break;
        }
        Assert.Equal(wells, wells.Keys.ToDictionary(id => id, id => after[id].Version));   // a row nothing changed keeps its version: it was not sent again
    }

    [Fact]
    public async Task A_rules_write_line_holds_See_the_rule_only_while_the_rule_stands()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        await work.Access.SetAsync(Closes("machine/z"), work.Actors.Root, Ct);
        clock.Now = clock.Now.AddMinutes(1);
        await work.Access.SetAsync(Closes("machine/y"), work.Actors.Root, Ct);
        clock.Now = clock.Now.AddMinutes(1);
        await work.Access.RemoveAsync("assistant", Acts.Close, null, "machine/z", null, work.Actors.Root, Ct);

        var rows = await Rows.Of(work, "decided", 5);   // the note, the removal, the two rules made, and the one link to the rule that stands

        var stands = Assert.Single(work.Access.Standing().Rules, r => r.Act == Acts.Close);
        Assert.Equal([Gate.IdOf(stands)], rows.Values.Where(r => r.Id.EndsWith("/rule", StringComparison.Ordinal)).Select(r => r.Subject));
    }
}
