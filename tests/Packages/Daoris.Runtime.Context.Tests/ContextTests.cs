using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime.Context.Tests;

public sealed class ContextTests
{
    static readonly Cast Pear = new("orchard", "pear"), Tide = new("harbour", "tide");
    static readonly Card Orchard = new("orchard") { Seeding = Seeding.Native, Models = [new("pear", 10_000), new("plum", 10_000)] };
    static readonly Card Harbour = new("harbour") { Seeding = Seeding.Plain, Models = [new("tide", 1_000)] };

    static Entry Said(int n, string text, int tokens) => new(n, Entry.Said, text, Tokens: tokens);
    static Entry Person(int n, string text) => new(n, Entry.Message, text, From: RuntimeProtocol.Person);

    [Fact]
    public void A_question_with_many_versions_names_each_place_and_its_source_once()
    {
        KeptFile old = new("map.pdf", "attachments/a/map.pdf", 4), current = new("map.pdf", "attachments/b/map.pdf", 9)
            { Reading = "attachments/b/map.txt" };
        static string Original(KeptFile f, int revision, string from) =>
            $"\n\n[Material map.pdf, version {revision}, from {from}]\nOpen the file at {f.Place}\n[End of material map.pdf]";
        var body = "Compare." + Original(old, 1, "person") + Original(current, 3, "studio");
        var question = new Entry(1, Entry.Question, body) { Files = [old, current] };
        var text = Window.Text(question);
        Assert.Contains("Compare.\n[Files under .daoris/attachments/]\n[version 1, from person] a/map.pdf\n[version 3, from studio] b/map.pdf", text);
        Assert.Contains("] b/map.txt", text);
        Assert.DoesNotContain("[End of material", text);
        Assert.Contains(text, Window.Assemble([question], [1], Seeding.Plain).Plain());
        Assert.Equal(body, question.Text);
        // Another session's question says so before its words, and the record keeps only the words.
        var theirs = new Entry(1, Entry.Question, body, From: "session:7") { Files = [old, current] };
        Assert.Equal($"[from session:7, which gets the last words of this turn as your answer]\n{text}", Window.Text(theirs));
        Assert.Equal(body, theirs.Text);
        // A quoted block in the person's own prose is not a list attached by Daoris.
        Assert.StartsWith(body + " Keep this.", Window.Text(question with { Text = body + " Keep this." }));
    }

    // One finished turn with a long result, then the person's next words, answered.
    static ContextLine Worked()
    {
        var act = new ActId(1, 1, "read-1");
        return ContextLine.Empty
            .Add(new(1, Entry.Instructions, "Water the trees.")).Add(new(2, Entry.Brief, "Look after the garden."), opensTurn: true)
            .Add(new(3, Entry.ActResult, new string('x', 8_000), Tokens: 2_000, Act: act) { Call = new(ActClass.Read, null, "garden.txt", ActEnd.Done) })
            .Add(Said(4, "It is dry.", 5)).Add(Person(5, "Use rain water only."), opensTurn: true).Add(Said(6, "I will.", 4)).Read();
    }

    [Fact]
    public void A_count_holds_for_the_agent_that_reads_and_only_as_long_as_it_is_about_what_that_one_has()
    {
        var fill = new Report.Fill(1, 700, 9_000, "pear");
        var counted = new WindowReadings().Open(Pear).Begin().Take(new Report.Ran(1, "orchard", null, "pear", null)).Take(fill).Take(new Report.TurnEnded(1, "yielded"));
        Assert.Equal(fill, counted.Count);
        Assert.Equal(fill, counted.Begin().Count);

        WindowReadings[] over = [counted.Begin().End(), counted.Take(new Report.ProviderCompacted()), counted.Open(Pear), counted.Open(Tide), counted.OpenAside()];
        Assert.All(over, r => Assert.Null(r.Count));
        // The size it told outlives the count, and what a summary's own program tells is about neither.
        Assert.All([.. over, counted.OpenAside().Take(new Report.Fill(2, 5, 50, "pear"))], r => Assert.Equal(9_000, r.SizeFor(Pear, Orchard, 0).Whole));
        Assert.Null(counted.CountFor(Tide));
    }

    [Fact]
    public void A_measure_told_before_its_model_is_confirmed_waits_for_it()
    {
        var early = new WindowReadings().Open(Pear).Begin().Take(new Report.Fill(1, 700, 5_000, "plum"));
        Assert.Equal((null, 10_000), (early.Count?.Tokens, early.SizeFor(Pear, Orchard, 0).Whole));
        var confirmed = early.Take(new Report.Ran(1, "orchard", null, "plum", null));
        Assert.Equal((700, 5_000), (confirmed.Count?.Tokens, confirmed.SizeFor(Pear, Orchard, 0).Whole));
    }

    static AccountModels Listed(string id, params Model[] models) => new(id, models) { Unread = "home" };

    [Fact]
    public void A_window_is_the_accounts_own_measured_first_then_listed_then_on_the_card()
    {
        Cast day = Pear with { Account = "day" }, spare = Pear with { Account = "spare" };
        AccountModels mine = Listed("me", new Model("pear", 50_000)), other = Listed("you", new Model("pear", 6_000));
        static (int?, WindowSource?) Told(WindowSize size) => (size.Whole, size.Source);

        var fresh = new WindowReadings();
        Assert.Equal((50_000, WindowSource.Listed), Told(fresh.SizeFor(day, Orchard, 0, mine)));
        // A maker that listed the model without its size, or nothing at all, leaves the card's word.
        Assert.All([Listed("me", new Model("pear", null)), Listed("me"), null], a => Assert.Equal((10_000, WindowSource.Card), Told(fresh.SizeFor(day, Orchard, 0, a))));

        // The maker measures under the full name of the model, and the short one was asked for.
        var worked = fresh.Open(day, "me").Begin().Take(new Report.Ran(1, "orchard", null, "pear-2026", "high")).Take(new Report.Fill(1, 700, 40_000, "pear-2026"));
        Assert.Equal((new Tier("pear-2026", "high"), null), (worked.RanFor(day), worked.RanFor(spare)));
        Assert.Equal((40_000, WindowSource.Measured), Told(worked.SizeFor(day, Orchard, 0, mine)));
        Assert.Equal((6_000, WindowSource.Listed), Told(worked.SizeFor(spare, Orchard, 0, other)));

        // It holds when the work comes back, at another effort too, and after a restart, when nobody has read yet who is signed in.
        var back = worked.Open(spare, "you").Open(day with { Effort = "low" }, "me");
        Assert.Null(back.Ran);
        Assert.All([mine, new("home") { Unread = "home" }], a => Assert.Equal((40_000, WindowSource.Measured), Told(back.SizeFor(day, Orchard, 0, a))));
        // Somebody else has signed in under the same name.
        Assert.Equal((6_000, WindowSource.Listed), Told(back.SizeFor(day, Orchard, 0, other)));
        Assert.Equal((null, null), Told(back.SizeFor(day, new("orchard") { Seeding = Seeding.Native, Models = [], AcceptsNamedModels = true }, 0, Listed("you"))));
    }

    [Fact]
    public void Parts_without_a_total_count_as_at_least_their_sum_and_a_size_alone_counts_nothing()
    {
        var size = new Report.Fill(1, null, 9_000, "pear");
        Assert.Null(size.Held());
        var parts = size with { Categories = [new("Messages", 600), new("Tools", 300), new("On demand", 5_000, Deferred: true)] };
        Assert.Equal(900, parts.Held());
        var small = Window.Assemble([Person(1, "hello")], [1]);
        Assert.Null(small.Excess(null, 800));
        Assert.Contains("900", small.Excess(null, 800, parts));
    }

    [Fact]
    public void The_account_tells_whose_words_each_entry_holds_and_who_measured_it()
    {
        var line = Worked();
        var readings = new WindowReadings().Open(Pear).Begin().Take(new Report.Fill(1, 2_500, 9_000, "pear"));
        var account = new ContextAccount(line, readings.SizeFor(Pear, Orchard, 1_000), Orchard.Seeding, readings, WindowRules.Default, asker: "service:work",
            waiting: [new(7, Entry.Continue, HandoverNote.Write(Tide, "The hose is out.")), new(8, Entry.Question, "Which side?", From: "session:7")]);

        Assert.Equal([("configuration", ContextPart.Setting), ("service:work", ContextPart.Request), ("provider", ContextPart.Work),
            ("agent", ContextPart.Work), ("person", ContextPart.Person), ("agent", ContextPart.Work)], account.Entries.Select(e => (e.Author, e.Part)));
        Assert.Equal([SizeSource.Estimate, SizeSource.Estimate, SizeSource.Both, SizeSource.Provider, SizeSource.Estimate, SizeSource.Provider],
            account.Entries.Select(e => e.SizeSource));
        Assert.Equal([("runtime", ContextPart.Handover), ("session:7", ContextPart.Team)], account.Waiting.Select(e => (e.Author, e.Part)));
        Assert.Equal((account.Entries.Sum(e => e.Size), 2_500, 9_000, 8_000, 6_400),
            (account.Fill, account.Live?.Tokens, account.Window, account.Limit, account.CompactAt));
    }

    [Fact]
    public void A_handover_is_told_and_planned_by_the_agent_that_comes()
    {
        var readings = new WindowReadings().Open(Pear).Begin().Take(new Report.Fill(1, 2_500, 9_000, "pear"));
        var size = readings.SizeFor(Tide, Harbour, 200);
        var account = new ContextAccount(Worked(), size, Harbour.Seeding, readings, WindowRules.Default);
        Assert.Equal((Tide, 1_000, 800, 640, (Report.Fill?)null), (account.Cast, account.Window, account.Limit, account.CompactAt, account.Live));

        var next = new Entry(7, Entry.Continue, HandoverNote.Write(Pear, "Water the roses."));
        var budget = WindowBudget.Of(size, Harbour.Seeding, new(Reserve: 200, Retain: 1))! with { Anew = true };
        var state = new ContextState(Worked(), next, readings.Count);
        Assert.Contains("past the limit of 800", budget.Excess(state));
        var trim = Assert.Single(budget.Plan(state).Trims);
        Assert.Equal(("heads", new EntrySpan(3, 3, 7)), (trim.Step, trim.Dropped.Single()));
        // What another maker counted says nothing about this one: only the shortened text is held against its window.
        Assert.Null(budget.Excess(state with { Line = state.Line.Trim(trim.Dropped, trim.Head) }));
        Assert.NotNull((budget with { Anew = false }).Excess(state with { Line = state.Line.Trim(trim.Dropped, trim.Head) }));
    }

    [Fact]
    public void A_summary_stands_for_older_turns_and_leaves_the_persons_words_and_what_is_open_in_place()
    {
        var line = ContextLine.Empty.Add(new(1, Entry.Brief, "Garden", Tokens: 20), opensTurn: true).Add(Said(2, "First half.", 300)).Add(Said(3, "Still asking.", 10))
            .Add(Person(4, "Roses first."), opensTurn: true).Add(Said(5, "Second half.", 300)).Add(Person(6, "And now?"), opensTurn: true).Read();
        var budget = new WindowBudget(600, Seeding.Native, 80, 1, 256);
        var held = new ContextState(line) { Held = ImmutableHashSet.Create(3) };
        Assert.Equal(new EntrySpan(2, 2), Assert.Single(budget.Plan(held).Summary!.Source));

        var state = new ContextState(line);
        var plan = budget.Plan(state);
        Assert.Empty(plan.Trims);
        Assert.Equal(new EntrySpan(2, 5), Assert.Single(plan.Summary!.Source));
        var request = SummaryPlan.Request(line.NextNumber);
        var reads = SummaryPlan.Reads(line.Entries, plan.Summary.Source, request, Seeding.Native, 400);
        Assert.Equal([2, 3, 4], reads.Entries.Select(e => e.N));

        var summary = Said(request.N + 1, "", 3) with { Text = "Half of it is done." };
        var written = state with { Line = line.Record(request).Record(summary) };
        Assert.Equal("no confirmed summary", budget.Finish(written, plan.Summary.Why, reads.Spans, null).Failed);
        var change = budget.Finish(written, plan.Summary.Why, reads.Spans, summary);
        Assert.Null(change.Failed);
        // Only what its agent read gives way, and of that the person's words stay, with the question they answered.
        Assert.Equal(["Garden", "Half of it is done.", "Still asking.", "Roses first.", "Second half.", "And now?"],
            written.Line.Trim(change.Dropped).Assemble().Entries.Select(e => e.Text));
    }

    static Entry Did(int n, string input, string result, ActClass of = ActClass.Read) =>
        new(n, Entry.ActResult, result, Act: new(1, 1, $"act-{n}")) { Call = new(of, null, input, ActEnd.Done) };

    [Fact]
    public void Whoever_starts_from_nothing_has_the_newest_results_before_it_and_the_place_of_every_other()
    {
        static string File(char of) => new(of, 4_000);
        var line = ContextLine.Empty.Add(new(1, Entry.Brief, "Garden"), opensTurn: true)
            .Add(Did(2, "beds.md", File('b'))).Add(Did(3, "roses.md", File('r'))).Add(Did(4, "paths.md", File('p'))).Add(Did(5, "roses.md", File('r'))).Read();
        // A quarter of what fits before room is made is 2,500, and each file is a good 1,000.
        var budget = new WindowBudget(12_500, Seeding.Plain, 80, 2, 256) { Anew = true };
        Assert.True(budget.Plan(new(line)).IsEmpty);

        budget = budget with { LooksUp = true };
        int[] Cut(ContextState state) => [.. budget.Plan(state).Trims.SelectMany(t => t.Dropped).Select(d => d.First)];
        // The roses were read twice and stand once.
        Assert.Equal([2, 3], Cut(new(line)));
        // What something open depends on, and what no agent confirmed reading, is not cut for being old.
        Assert.Equal([3], Cut(new(line) { Held = ImmutableHashSet.Create(2) }));
        Assert.Equal([2, 3], Cut(new(line.Add(Did(6, "gate.md", "open")))));
        Assert.Empty(Cut(new(line with { Covered = [1] })));
        // A turn that only talked leaves the files of the one before in place, and one that read a file takes over from it.
        budget = budget with { Retain = 1 };
        var talked = line.Add(Person(6, "Are they dry?"), opensTurn: true).Add(Said(7, "The paths are.", 5)).Read();
        Assert.Equal([2, 3], Cut(new(talked)));
        Assert.Equal([2, 3, 4, 5], Cut(new(talked.Add(Person(8, "And the gate?"), opensTurn: true).Add(Did(9, "gate.md", File('g'))).Read())));

        var trim = Assert.Single(budget.Plan(new(line)).Trims);
        var after = line.Trim(trim.Dropped, trim.Head);
        Assert.True(budget.Plan(new(after)).IsEmpty);
        var window = after.Assemble(Seeding.Plain);
        Assert.Equal(["Garden", new('b', 256), new('r', 256), File('p'), File('r')], window.Entries.Select(e => e.Text));
        var beds = window.Entries.Single(e => e.Reference == 2);
        Assert.Equal(File('b'), beds.Whole!.Text);
        Assert.Contains(beds.Whole.Place, window.Plain());
        Assert.NotEqual(beds.Whole.Place, window.Entries.Single(e => e.Reference == 3).Whole!.Place);
        // Once a summary takes their place, the one it names is still there to be opened.
        Assert.Equal([beds.Whole, window.Entries.Single(e => e.Reference == 3).Whole], after.Originals);
        var summary = new Entry(after.NextNumber, Entry.Summary, $"The beds are in {beds.Whole.Place}.");
        Assert.Equal([beds.Whole], after.Record(summary).Trim([new(6, 7, summary.N), new(4, 5, summary.N)]).Originals);
        // A copy names the same files, so they are written once however often one is asked on.
        var numbers = line.Entries.ToDictionary(e => e.N, e => e.N + 1);
        var copy = new ContextLine([.. line.Entries.Select(e => e with { N = e.N + 1 })], [.. numbers.Values], [2], []);
        Assert.Equal(window.Entries.Select(e => e.Whole), after.ShortenedIn(numbers, 5).Aggregate(copy, (at, made) => at.Repeat(made)).Assemble().Entries.Select(e => e.Whole));
    }

    [Fact]
    public void What_was_given_to_an_act_is_cut_too_and_still_says_what_it_was_about()
    {
        var text = "玫瑰 " + new string('y', 3_000);
        string[] inputs = [$$"""{"content":"{{text}}","file_path":"beds.md"}""", $$"""[{"diff":"{{text}}","path":"beds.md"}]""", "cat > beds.md <<EOF\n" + text, """{"file_path":"beds.md"}"""];
        var line = inputs.Aggregate(ContextLine.Empty.Add(new(1, Entry.Brief, "Garden"), opensTurn: true), (at, input) => at.Add(Did(at.NextNumber, input, "written", ActClass.Write)))
            .Add(Person(6, "And now?"), opensTurn: true).Read();
        var trim = Assert.Single(new WindowBudget(2_500, Seeding.Plain, 80, 1, 256).Plan(new(line)).Trims);
        Assert.Equal([2, 3, 4], trim.Dropped.Select(d => d.First));

        var window = line.Trim(trim.Dropped, trim.Head).Assemble(Seeding.Plain);
        Call[] calls = [.. window.Entries.Select(e => e.Call).OfType<Call>()];
        Assert.Equal([.. inputs[..3], null], calls.Select(c => c.Whole?.Text));
        Assert.All(calls[..3], c => Assert.Contains(c.Whole!.Place, window.Plain()));
        var (written, changed) = (JsonDocument.Parse(calls[0].Input).RootElement, JsonDocument.Parse(calls[1].Input).RootElement[0]);
        Assert.Equal(("beds.md", "beds.md", text[..256] + "…"), (written.GetProperty("file_path").GetString(), changed.GetProperty("path").GetString(), written.GetProperty("content").GetString()));
        Assert.Contains("玫瑰", calls[0].Input);
        Assert.Equal(inputs[2][..256], calls[2].Input);
    }

    [Fact]
    public void A_copy_begins_with_the_room_already_made_and_one_from_an_earlier_line_with_what_stood_there()
    {
        // The result is cut to its beginning, the person says more, and then a summary takes the place of all that work.
        var line = Worked().Trim([new(3, 3, 7)], head: 10).Add(Person(8, "And the roses?"), opensTurn: true).Add(Said(9, "They are fine.", 5));
        line = line.Record(new(10, Entry.Summary, "The garden is dry.", Tokens: 6)).Trim([new(7, 7, 10), new(4, 4, 10)]);

        // The brief is the second entry of a copy, and the instructions come later.
        ContextLine Copy(int last)
        {
            var taken = line.Entries.Where(e => e.N > 1 && e.N <= last && e.Reference is null && e.Kind != Entry.Summary).ToArray();
            var numbers = taken.Select((e, i) => (e.N, There: i + 2)).ToDictionary(p => p.N, p => p.There);
            var copy = new ContextLine([.. taken.Select(e => e with { N = numbers[e.N] })], [.. numbers.Values], [], []);
            return line.ShortenedIn(numbers, last).Aggregate(copy, (at, made) => at.Repeat(made));
        }
        static string[] Texts(ContextLine line) => [.. line.Assemble().Entries.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text)];

        var whole = Copy(9);
        Assert.Equal(Texts(line), Texts(whole));
        Assert.Contains(whole.Entries, e => e.Text.Length == 8_000);
        // A copy of the copy is no different.
        line = whole;
        Assert.Equal(Texts(whole), Texts(Copy(8)));
        var size = new WindowSize(Pear, 10_000, 0);
        var summary = Assert.Single(new ContextAccount(whole, size, Seeding.Native, new(), null).Entries, e => e.Source == Entry.Summary);
        Assert.Equal([new(9, 9, 10), new(4, 4, 10)], summary.StandsFor!);

        // Before the summary the result was cut already, and before that it was whole.
        Assert.Equal(["Look after the garden.", new('x', 10), "It is dry.", "Use rain water only.", "I will.", "And the roses?"], Texts(Copy(7)));
        Assert.Contains(Texts(Copy(5)), t => t.Length == 8_000);
    }

    [Fact]
    public void A_window_nobody_measured_is_shortened_only_when_asked_and_never_refuses()
    {
        var line = Worked();
        var size = new WindowReadings().SizeFor(new("elsewhere", "unknown"), null, 200);
        Assert.Equal((null, null), (size.Whole, size.Limit));
        Assert.Null(WindowBudget.Of(size, Seeding.Native, new(Retain: 1)));
        var asked = WindowBudget.Of(size, Seeding.Native, new(Retain: 1), line.Assemble().Fill)!;
        Assert.True(asked.Unmeasured);
        Assert.Equal("heads", Assert.Single(asked.Plan(new(line) { Asked = true }).Trims).Step);
        Assert.Null(asked.Excess(new(line, Person(7, new string('y', 90_000)))));
    }
}
