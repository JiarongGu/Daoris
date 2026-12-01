using System.Text.Json;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A session pinned and caught up, on the Lines side: the presses that stop, finish and say, the queued words, what each part does now, the limit wait and the story's classes.</summary>
public class SessionActsTests
{
    static readonly Started Begun = new("q", "r", "run", "q", "T", "B", "A", "base", "c", "p", "stub");
    static readonly PartOpened Open = new(1, "stub", "a", "a-id", "conv", "start");

    static LineState Of(params LineFact[] facts) => LineState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (LineFact)Begun)));

    [Fact]
    public void A_live_line_offers_stop_finish_and_stop_the_turn_as_separate_presses_and_its_form_sends_at_the_end_of_the_turn_or_now()
    {
        var live = LineRows.Describe("q", Of(Open)).First();
        var over = LineRows.Describe("q", Of(Open, new Stopped("x"))).First();

        Assert.All(new[] { "stop", "finish", "stop-turn" }, verb => Assert.True(live.Offers(verb)));
        Assert.Equal([false, false, true], new[] { "finish", "stop-turn", "stop" }.Select(v => live.Acts.Single(a => a.Verb == v).Confirm));   // only stopping the whole line is held to confirm
        Assert.Equal(("say", "say", "lines.act.say-now"), (live.Form!.Send.Verb, live.Form.Urgent!.Verb, live.Form.Urgent.Label.Key));
        Assert.Empty(over.Acts);
    }

    [Fact]
    public void A_queued_word_is_a_row_to_send_now_remove_or_edit_and_a_withdrawn_or_reworded_word_changes_the_queue()
    {
        var said = new Said(1, "later", Level.Ordinary, "owner", null);

        var rows = LineRows.Describe("q", Of(Open, said)).ToList();
        var word = rows.Single(r => r.Kind == "word");

        Assert.Equal(("word/q/1", "q", Shape.Form, "later"), (word.Id, word.Subject, word.Shape, word.Form!.Initial));
        Assert.Equal(["send-now", "remove"], word.Acts.Select(a => a.Verb));
        Assert.Equal("edit", word.Form.Send.Verb);
        Assert.DoesNotContain("word/q/1", rows[0].Children);   // the parts are the line's children, the queue stands beside them
        Assert.Empty(Of(Open, said, new Withdrawn(1)).Pending);
        Assert.Equal("better", Of(Open, said, new Reworded(1, "better")).Pending.Single().Words);
        Assert.DoesNotContain(LineRows.Describe("q", Of(Open, said, new Withdrawn(1))), r => r.Kind == "word");
    }

    [Fact]
    public void A_part_says_what_it_does_now_offers_stop_while_it_runs_and_its_output_is_its_last_message_of_a_turn()
    {
        var running = LineRows.Describe("q", Of(Open)).ToList();
        var asking = LineRows.Describe("q", Of(Open, new OwnerAsked("question/1"))).Single(r => r.Kind == "part");
        var ended = LineRows.Describe("q", Of(Open, new TurnEnded(1, "all done"), new PartEnded(1, "Done"))).ToList();

        var part = running.Single(r => r.Kind == "part");
        Assert.Equal(("lines.part.thinking", "stop-turn"), (part.WaitsOn!.Words!.Key, part.Acts.Single().Verb));
        Assert.Equal("lines.part.permission", asking.WaitsOn!.Words!.Key);
        Assert.Equal("lines.part.silent", running.Single(r => r.Shape == Shape.Well).Title.Words!.Key);
        var done = ended.Single(r => r.Kind == "part");
        Assert.Empty(done.Acts);
        Assert.Equal("all done", ended.Single(r => r.Shape == Shape.Well).Title.Authored);
        Assert.Contains(ended.Single(r => r.Shape == Shape.Well).Id, done.Children);
    }

    [Fact]
    public void A_line_at_a_limit_says_when_it_goes_on_and_on_which_account_and_offers_the_account_that_is_ready()
    {
        var at = new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
        var state = Of(Open, new PartEnded(1, "Limit"), new Waits(Line.PlaceWait));

        var row = LineRows.Describe("q", state, new LimitView("work", at, "spare")).First();
        var plain = LineRows.Describe("q", state, new LimitView("work", null, null)).First();

        Assert.Equal(("lines.waits.limit", "work"), (row.WaitsOn!.Words!.Key, row.WaitsOn.Words.Args!["account"]));
        Assert.Equal(at.ToString("u", System.Globalization.CultureInfo.InvariantCulture), row.WaitsOn.Words.Args["at"]);
        var goOn = row.Acts.Single(a => a.Verb == "go-on");
        Assert.Equal("spare", goOn.Label.Args!["account"]);
        Assert.DoesNotContain(plain.Acts, a => a.Verb == "go-on");
    }

    [Fact]
    public void An_ended_turn_is_one_line_the_newest_stays_whole_and_the_steps_that_matter_are_classed_so_none_is_folded_away()
    {
        var at = DateTimeOffset.UnixEpoch;
        LineFact[] facts = [Open, new TurnEnded(1, "first\nand more"), new Said(1, "ok", Level.Ordinary, "owner", null), new TurnEnded(1, "second"), new PartEnded(1, "Error"), new Submitted("abc")];

        var rows = StoryRows.Of("l", [.. facts.Select(f => (at, f))]).ToList();

        var entries = rows.Where(r => r.Id.Length == "story/l/000000".Length).ToList();
        Assert.Equal(["part", "turn", "owner", "turn", "failure", "effect"], entries.Select(r => r.Class));
        Assert.Equal(Shape.Fold, entries[1].Shape);
        Assert.Equal("first", entries[1].Title.Authored);
        var inside = rows.Single(r => r.Id == entries[1].Children.Single());
        Assert.Equal(("first\nand more", Shape.SaidAgent), (inside.Title.Authored, inside.Shape));
        Assert.Equal(Shape.SaidAgent, entries[3].Shape);   // the newest turn is what the owner reads
        Assert.All(entries.Where(r => r.Class is "failure" or "effect" or "owner" or "part"), r => Assert.NotEqual(Shape.Fold, r.Shape));
    }
}

/// <summary>The presses on a live line, through its row source.</summary>
[Trait("Category", "Process")]
public class SessionPressTests
{
    static CancellationToken Bound => World.Bound;

    static Press Of(string row, string verb, object? payload = null) => new(row, verb, payload is null ? null : JsonSerializer.SerializeToElement(payload));

    [Fact]
    public async Task Finish_is_a_word_for_the_turns_end_stop_the_turn_is_a_word_at_once_and_a_queued_word_is_removed_or_edited_by_press()
    {
        using var world = new World();
        var line = await world.Start("Wait", "stub:wait");
        var row = $"line/{line.Value}";

        Assert.Null((await world.Lines.Rows.PressAsync(Of(row, "finish"), Bound)).Refusal);
        await world.Lines.SayAsync(line, "first", Level.Ordinary, "owner", Bound);
        await world.Lines.SayAsync(line, "second", Level.Ordinary, "owner", Bound);
        var queued = $"word/{line.Value}/";
        Assert.Null((await world.Lines.Rows.PressAsync(Of(queued + "2", "remove"), Bound)).Refusal);
        Assert.Null((await world.Lines.Rows.PressAsync(Of(queued + "3", "edit", new { words = "better" }), Bound)).Refusal);
        Assert.Null((await world.Lines.Rows.PressAsync(Of(row, "stop-turn"), Bound)).Refusal);

        var facts = world.Facts(line);
        Assert.Contains(facts.OfType<Said>(), s => s is { Words: Line.FinishWords, Level: Level.Ordinary, By: "owner" });
        Assert.Contains(facts.OfType<Said>(), s => s is { Words: Line.StopTurnWords, Level: Level.Now, By: "owner" });
        Assert.Contains(facts.OfType<Withdrawn>(), w => w.Word == 2);
        Assert.Contains(facts.OfType<Reworded>(), w => w is { Word: 3, Words: "better" });
        await world.Lines.StopAsync(line, "done with the test", Bound);
    }
}
