using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

// Two makers, as their drivers describe them. A real host takes the cards from its drivers and hands every report of a run to readings.Take.
Card orchard = new("orchard") { Seeding = Seeding.Native, Models = [new("pear", 200_000)] };
Card harbour = new("harbour") { Seeding = Seeding.Plain, Models = [new("tide", 3_000)] };
Cast first = new("orchard", "pear"), second = new("harbour", "tide");
WindowRules rules = new(Reserve: 1_000, Retain: 1);

// The conversation is the host's own. The agent reads a file, and the person changes the task.
var line = ContextLine.Empty.Add(new(1, Entry.Instructions, "Look after the garden and say what you did."))
    .Add(new(2, Entry.Brief, "Find out which beds are dry and water them."), opensTurn: true)
    .Add(new(3, Entry.ActResult, string.Concat(Enumerable.Repeat("bed 7: dry since Monday\n", 400)), Tokens: 3_600, Act: new(1, 1, "read-1"))
        { Call = new(ActClass.Read, null, "beds.txt", ActEnd.Done) })
    .Add(new(4, Entry.Said, string.Concat(Enumerable.Repeat("Bed 7 was dry. I watered it and wrote down how much it took. ", 150)), Tokens: 2_250))
    .Add(new(5, Entry.Message, "Use rain water only.", From: "person"), opensTurn: true)
    .Add(new(6, Entry.Said, "The barrel is half full. I filled two cans.", Tokens: 12));

var readings = new WindowReadings().Open(first).Begin();
Report[] reports = [new Report.Ran(1, "orchard", null, "pear", null), new Report.Fill(1, 6_240, 180_000, "pear"), new Report.TurnEnded(1, "yielded")];
foreach (var report in reports) readings = readings.Take(report);
line = line.Read();
Tell("The first agent has worked", new(line, readings.SizeFor(first, orchard, rules.Reserve), orchard.Seeding, readings, rules, asker: "person"));

// Another maker's agent goes on. Its window is far smaller, and the first one's count says nothing about it. It can read files in its folder.
var size = readings.SizeFor(second, harbour, rules.Reserve);
var note = new Entry(7, Entry.Continue, HandoverNote.Write(first, "Two cans are full. Beds 8 and 9 are left."));
Tell("Before the handover, for the second", new(line, size, harbour.Seeding, readings, rules, asker: "person", waiting: [note]));
var budget = WindowBudget.Of(size, harbour.Seeding, rules)! with { Anew = true, LooksUp = true };
line = line.Record(note);
var state = new ContextState(line, note);
Console.WriteLine($"It cannot take this: {budget.Excess(state)}.");

var plan = budget.Plan(state);
foreach (var trim in plan.Trims)
{
    state = state with { Line = state.Line.Trim(trim.Dropped, trim.Head) };
    Console.WriteLine($"Room made: {trim.Step}, {trim.Dropped.Sum(span => span.Numbers().Count())} entry.");
}
if (plan.Summary is { } wanted)
{
    // Any agent can write the summary. This one is made up, and the budget judges it like any other.
    var request = SummaryPlan.Request(state.Line.NextNumber);
    var reads = SummaryPlan.Reads(state.Line.Entries, wanted.Source, request, orchard.Seeding, readings.SizeFor(first, orchard, rules.Reserve).Limit);
    var beds = reads.Entries.First(e => e.Whole is not null).Whole!;
    var summary = new Entry(request.N + 1, Entry.Summary, $"Bed 7 was dry since Monday and is watered. The others are in {beds.Place}.");
    state = state with { Line = state.Line.Record(request).Record(summary) };
    var change = budget.Finish(state, wanted.Why, reads.Spans, summary);
    state = state with { Line = state.Line.Trim(change.Dropped) };
    Console.WriteLine($"Room made: summary of {reads.Items.Length} entries{(change.Failed is { } why ? $", which failed: {why}" : "")}.");
}
// What was cut short names a file with all of it, and so does the summary. The host writes those before it opens the agent.
foreach (var original in state.Line.Originals)
    Console.WriteLine($"To put into its folder: {original.Place}, {original.Text?.Length} characters.");
Console.WriteLine(budget.Excess(state) is { } still ? $"It still cannot take it: {still}." : "Now it fits.");

readings = readings.Open(second).Begin();
line = state.Line.Give(note.N, opensTurn: true);
Tell("The second agent goes on", new(line, size, harbour.Seeding, readings, rules, asker: "person"));

static void Tell(string title, ContextAccount account)
{
    Console.WriteLine($"\n{title}: {account.Cast!.Provider}/{account.Cast.Model}");
    Console.WriteLine($"  {(account.Live is { } live ? $"{live.Held()} counted by its maker, " : "not counted by its maker, ")}{account.Fill} estimated by Daoris");
    Console.WriteLine($"  window {account.Window}, {account.Limit} of it for the context, room is made at {account.CompactAt}");
    foreach (var entry in account.Entries) Write(entry, "");
    foreach (var entry in account.Waiting) Write(entry, "  (comes next)");
    static void Write(ContextPiece e, string mark) =>
        Console.WriteLine($"  {e.N,3}  {e.Part,-9} {e.Author,-14} {e.Size,5}  {e.SizeSource,-9} {e.Text.ReplaceLineEndings(" ")[..Math.Min(48, e.Text.Length)]}{mark}");
}
