using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Xunit;
using Xunit.Abstractions;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>The person opens a conversation of its own from a line of another one (note 92).</summary>
public sealed class BranchTests(ITestOutputHelper output)
{
    readonly Scripted builder = Held(), other = Held("second");

    static async Task<Message> Open(Rig rig, string from, string at, string words, params (string Name, string Value)[] more)
    {
        var attrs = more.Aggregate(Attrs.None.With("from", from).With("at", at), (all, a) => all.With(a.Name, a.Value));
        var answer = await rig.Window.CallAsync(new Message(Start, "window")
            { Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = words, Attrs = attrs });
        return answer.Reply?.Message ?? throw new InvalidOperationException(answer.Reason);
    }

    [Fact]
    public async Task Another_maker_goes_on_from_a_line_in_the_same_folder_while_the_first_conversation_stays_open_and_a_restart_keeps_both()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "which colour?");
        await rig.SayAndRun(id, "the blue one", 2);
        await rig.Yield(id, builder.Current, "noted, blue");
        var line = rig.Record().Where(Rig.Written(Entered, id)).Select(m => Rig.Body(m)["entry"]!)
            .Single(e => e["text"]!.ToString() == "which colour?")["n"]!.ToString();

        var started = await Open(rig, id, line, "make it green", ("provider", "second"));

        Assert.True(started.Kind == Started, started.Text);
        var branch = started.Subject;
        // Who asked for it and where it was opened from are two answers.
        var asked = Rig.Body(rig.Record().Single(Rig.Written(Requested, branch)));
        Assert.Equal((Person, id, line), (asked["from"]!.ToString(), asked["origin"]!["session"]!.ToString(), asked["origin"]!["entry"]!.ToString()));
        await rig.Ran(branch, 1);
        var start = Assert.Single(other.Starts);
        Assert.Equal(["build", "which colour?"], start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Equal((Entry.Message, "make it green"), (other.Turns.Single().Input.Kind, other.Turns.Single().Input.Text));
        Assert.Equal(builder.Starts.Single().Folder, start.Folder);
        await rig.Yield(branch, other.Current, "green it is");
        await rig.SayAndRun(id, "blue, as I said", 3);
        await rig.Yield(id, builder.Current, "blue");

        await using var again = await rig.Restart();
        await again.SayAndRun(branch, "and the trim", 2);
        Assert.Equal(["build", "which colour?", "make it green", "green it is"],
            other.Starts.Last().Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
    }

    // One file read twice with a change between, one written, a command that was cut off, and words changed while they waited.
    [Fact]
    public async Task Every_direction_has_each_line_as_it_stood_and_the_record_holds_its_words_once()
    {
        const string Path = """{"file_path":"beds.md"}""";
        string First = "first beds " + new string('a', 9_000), Second = "second beds " + new string('b', 9_000);
        var note = JsonSerializer.Serialize(new { content = "a note \"所写\"\n" + new string('c', 9_000), file_path = "note.md" });
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        void Does(Scripted by, int turn, string act, ActClass of, string input, string? result)
        {
            ActId name = new(by.Starts.Last().Run, turn, act);
            by.Current.Report(new Report.ActProposed(name, of, null, input));
            if (result is not null) by.Current.Report(new Report.ActDone(name, result, 2_000));
        }
        var id = await rig.Running();
        Does(builder, 1, "one", ActClass.Read, Path, First);
        await rig.Yield(id, builder.Current, "which colour?");
        await rig.SayAndRun(id, "the blue one", 2);
        Does(builder, 2, "two", ActClass.Read, Path, Second);
        Does(builder, 2, "note", ActClass.Write, note, "written");
        Does(builder, 2, "cut", ActClass.Run, "count the beds", null);
        await rig.Call(Say, id, "and the gate");
        var waits = rig.Record().Last(Rig.Written(Entered, id));
        Assert.Equal(CarriedOut, (await rig.Window.CallAsync(new Message(Revise, id) { Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = "and the old gate",
            Attrs = Attrs.None.With(EntryAttr, Rig.Body(waits)["entry"]!["n"]!.GetValue<int>()) })).Reply!.Message.Kind);
        builder.Current.Text("noted, blue");
        builder.Current.End("yielded");
        await rig.Ran(id, 3);
        await rig.Yield(id, builder.Current, "and the gate it is");

        // The whole fold of the record, as a restart reads it. What was cut short to make room is worked out from these lines.
        static Session Read(Rig rig, string id) => rig.Record().Where(m => SessionFact.Watched.Contains(m.Message.Kind))
            .Aggregate(new SessionTable(StringComparer.Ordinal), (t, m) => t.Fold(SessionFact.Read(m.Message), m.Seq, m.At)).Sessions[id];
        static string[] Lines(Session session, int last = int.MaxValue) => [.. session.Entries.Where(e => e.N <= last && e.Reference is null && e.Kind != Entry.Instructions)
            .Select(e => JsonSerializer.Serialize(e with { N = 0 }, SessionFact.Wire))];
        async Task<string> From(string from, Entry line, string words)
        {
            var started = await Open(rig, from, $"{line.N}", words, ("provider", "second"));
            Assert.True(started.Kind == Started, started.Text);
            await rig.Ran(started.Subject, 1);
            return started.Subject;
        }
        var whole = Read(rig, id);
        Assert.Equal(["and the old gate"], whole.Entries.Where(e => e.Revised == true).Select(e => e.Text));
        Assert.Equal([First, Second, "written"], whole.Entries.Where(e => e.Call?.End == ActEnd.Done).Select(e => e.Text));
        Assert.Single(whole.Entries, e => e.Kind == Entry.CutOff);
        // From the middle, from the end, and from the end of that one, by another maker.
        var middle = whole.Entries.Single(e => e.Text == "which colour?");
        var early = await From(id, middle, "make it green");
        var late = await From(id, whole.Entries[^1], "make it red");
        Does(other, 1, "three", ActClass.Read, Path, "third beds");
        await rig.Yield(late, other.Current, "red it is");
        var again = await From(late, Read(rig, late).Entries[^1], "make it dark red");

        var at = middle.N;
        Assert.Equal([.. Lines(whole, at), "make it green"], [.. Lines(Read(rig, early))[..^1], Read(rig, early).Entries[^1].Text]);
        var red = Lines(Read(rig, late));
        Assert.Equal(Lines(whole), red[..Lines(whole).Length]);
        Assert.Equal(red, Lines(Read(rig, again))[..red.Length]);
        // Whoever has only the record reads the same from it, line by line, also where the line has come through another one.
        foreach (var direction in (string[])[early, late, again])
        {
            var reads = new List<long>();
            var copy = ((SessionFact.Branched)SessionFact.Read(rig.Record().Single(Rig.Written(Branched, direction)).Message))
                .Whole(seq => { reads.Add(seq); return rig.Store.Get(seq)!.Message; }).Copy!;
            var lines = Read(rig, direction).Entries.Where(e => e.Kind != Entry.Instructions).Take(copy.Entries.Count).ToArray();
            Assert.Equal(lines, copy.Entries);
            Assert.Equal(copy.Entries.Where(e => e.Reference is null).Sum(e => 1 + (e.Call is null ? 0 : 1) + (e.Revised is null ? 0 : 1)), reads.Count);
        }
        var bodies = rig.Record().Select(m => m.Message.Body).ToArray();
        output.WriteLine($"{bodies.Sum(b => b.Length)} characters on record, {rig.Record().Where(m => m.Message.Kind == Branched).Sum(m => m.Message.Body.Length)} of them for three directions");
        foreach (var words in (string[])["first beds", "second beds", new('c', 9_000), "third beds"]) Assert.Single(bodies, b => b.Contains(words));

        // After a restart the next maker still gets every one of them.
        await rig.Yield(again, other.Current, "dark red it is");
        await using var next = await rig.Restart();
        await next.SayAndRun(again, "and the trim", 2);
        var had = other.Starts.Last().Window;
        Assert.Equal([First, Second, "written", "third beds"], had.Where(e => e.Call?.End == ActEnd.Done).Select(e => e.Whole?.Text ?? e.Text));
        Assert.Equal(note, had.Where(e => e.Call?.Class == ActClass.Write).Select(e => e.Call!.Whole?.Text ?? e.Call.Input).Single());
    }

    [Fact]
    public async Task A_direction_that_goes_on_in_another_folder_leaves_the_first_conversations_project_behind()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "which colour?");
        async Task<string?> Workspace(params (string, string)[] more)
        {
            var started = await Open(rig, id, "2", "make it green", [("provider", "second"), .. more]);
            Assert.True(started.Kind == Started, started.Text);
            return Rig.Body(rig.Record().Single(Rig.Written(Requested, started.Subject)))["place"]!["workspace"]?.ToString();
        }
        Assert.Equal("w", await Workspace());
        Assert.Null(await Workspace(("folder", "/work/elsewhere")));
    }

    [Fact]
    public async Task Said_another_way_a_message_and_what_followed_stay_behind_and_a_line_that_is_not_there_is_refused()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "which colour?");

        var brief = await Open(rig, id, "2", "build a shed", ("provider", "second"), ("instead", "true"));
        await rig.Ran(brief.Subject, 1);

        Assert.Equal((Entry.Brief, "build a shed"), (other.Turns.Single().Input.Kind, other.Turns.Single().Input.Text));
        Assert.Equal(Refused, (await Open(rig, id, "99", "go on")).Kind);
        Assert.Equal(Refused, (await Open(rig, id, "3", "go on", ("instead", "true"))).Kind);
        Assert.Equal(Refused, (await Open(rig, "nobody", "2", "go on")).Kind);
    }
}
