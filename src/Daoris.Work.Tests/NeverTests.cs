using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>The four answers of a permission card (Once, From now on, No, Never): Never answers no and writes a deny rule at the scope it names, for every role, so no agent does the act there whoever asks.</summary>
public class NeverTests
{
    static readonly CancellationToken Ct = CancellationToken.None;

    static async Task<Row> Shown(IRowSource questions, string id)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in questions.Watch(deadline.Token))
            if (change is Upserted { Row: { Shape: Shape.Card } r } && r.Id == id) return r;
        throw new InvalidOperationException($"no card {id}");
    }

    [Fact]
    public async Task A_never_answers_no_and_writes_a_deny_rule_for_every_role_at_the_scope_it_names_so_another_role_asking_there_is_refused_and_the_card_offers_it_after_no()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var questions = work.Rows.Single(r => r.Kind == "question");
        var id = await work.AskRun(new Question("line:l:never", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l")
            { Place = "machine/ws/repo", ActKind = Call.Run, Suggestion = new("builder", ["npm publish *"]) }, Ct);
        var card = await Shown(questions, $"question/{id.Value}");

        Assert.Equal(["yes", "for-60", "for-1440", "always-repository", "always-group", "always-machine", "no", "never-repository", "never-group", "never-machine"], card.Acts.Select(a => a.Verb).Where(v => !v.Contains(':')));   // Once, From now on, No, Never
        var never = card.Acts.Single(a => a.Verb == "never-group");
        Assert.Equal(("work.act.never", "work.act.always.in.group", true), (never.Menu!.Key, never.Group!.Key, never.Confirm));   // an item of the Never menu under its scope
        Assert.Equal("work.act.always.while", card.Acts.Single(a => a.Verb == "for-60").Group!.Key);   // the lifetimes stand in From now on, under their own heading
        Assert.Equal("work.act.always", card.Acts.Single(a => a.Verb == "for-60").Menu!.Key);

        Assert.Null((await questions.PressAsync(new Press(card.Id, "never-group", null, card.Version, work.Actors.Root), Ct)).Refusal);

        Assert.Equal(Outcome.Refused, (await work.Answer(id)).Outcome);   // the ask is answered no
        var rule = Assert.Single(work.Access.Standing().Rules, r => r.Effect == Effect.Deny);
        Assert.Equal(("*", Call.Run, "npm publish *", "machine/ws"), (rule.Role, rule.Act, rule.Pattern, rule.Place));   // every role, at the group the press named
        Assert.Equal(Effect.Deny, work.Access.Decide(Call.Running("reviewer", "machine/ws/other", "line:x", [p => p == "npm publish *"])).Effect);   // another role, another repository of the group
        Assert.Equal(Effect.Ask, work.Access.Decide(Call.Running("builder", "machine/else", "line:x", [p => p == "npm publish *"])).Effect);   // outside the scope nothing was said
    }

    [Fact]
    public async Task A_card_that_asks_a_judgement_offers_yes_and_no_and_never_a_rule()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        using var work = s.Work(clock);
        var questions = work.Rows.Single(r => r.Kind == "question");
        var id = await work.AskAsync(new Question("line:l:land", "m", null, true, "w", "y", "n", "l", "h", clock.Now.AddHours(1), "l") { ActKind = IReviews.Land, Place = "machine/ws/repo" }, Ct);

        var card = await Shown(questions, $"question/{id.Value}");

        Assert.Equal(["yes", "no"], card.Acts.Select(a => a.Verb));
    }
}
