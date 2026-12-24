using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

/// <summary>The power goes at any point of a conversation (note 204). What was on the disk by then is all the next start has.</summary>
public sealed class RestartTests
{
    const string Team = """
        {
          "version": 1,
          "defaults": { "cast": { "provider": "scripted", "model": "model-that-ran", "effort": "high" } },
          "roles": { "builder": { "delegates": [{ "role": "reviewer" }] }, "reviewer": { "cast": { "provider": "second" } } }
        }
        """;

    static SessionTable Folded(Rig rig)
    {
        var table = new SessionTable(StringComparer.Ordinal);
        foreach (var row in rig.Record().Where(row => SessionFact.Watched.Contains(row.Message.Kind) && !row.Message.Request))
            table = table.Fold(SessionFact.Read(row.Message), row.Seq, row.At);
        return table;
    }

    // One conversation with files, words said in the middle of a turn, another effort, a question to a colleague and its answer. A task's writer, whose
    // folder is leased to it, has the same one. It is cut after every commit there was, and the person then says one thing more.
    [Theory]
    [ClassData(typeof(Both))]
    public async Task Wherever_the_power_went_the_conversation_goes_on_and_nothing_is_lost_or_done_twice(bool leased)
    {
        var folder = leased ? $"{Rig.Home}/copies/copy" : "/work/here";
        var never = new TaskCompletionSource().Task;
        var builder = new Scripted(Rig.Provider, never, handsBack: false, resumes: true, midTurn: true) { Adjusting = (_, _) => Task.FromResult(true) };
        var reviewer = new Scripted("second", never, handsBack: false, resumes: true);
        await using var rig = await Rig.Open(Team, null, builder, reviewer);
        await rig.Files.CreateFolderAsync(FilePath.Parse(folder));
        async Task<string> Keep(string name, byte content) => KeptFile.Write([await KeptFile.KeepAsync(new HalClient(rig.Window), Rig.Home, name,
            new byte[] { content }, rig.Clock.Now + FakeClock.Lease, Patience.Token)])!;
        var begin = rig.Starting("first words", folder: folder) with { Key = "start" };
        begin = begin with { Attrs = begin.Attrs.With(FilesAttr, await Keep("one.bin", 1)) };
        if (leased) begin = begin with { Attrs = begin.Attrs.With("lease", "copy") };
        var id = (await (leased ? rig.Work : rig.Window).CallAsync(begin).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        var began = rig.Store.Commits.TakeWhile(c => !c.Messages.Any(m => m.Message.Kind == Requested)).Count() + 1;
        // Nothing waits for these answers after a restart, so each request carries a key, as the window's do.
        async Task Speak(string text, string? files = null) => Assert.Equal(CarriedOut, (await rig.Window.CallAsync(new Message(Say, id)
        {
            Key = text, Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = text, Attrs = files is null ? Attrs.None : Attrs.None.With(FilesAttr, files),
        }).WaitAsync(Patience.Token)).Reply!.Message.Kind);
        Task<long> Finish(string text) => rig.Yield(id, builder.Current, text, rig.Record()[^1].Seq);

        await rig.Ran(id, 1);
        await Finish("answer one");
        await Speak("second words", await Keep("two.bin", 2));
        await rig.Ran(id, 2);
        await Speak("words in the middle");
        await rig.Until(Rig.Written(Taken, id));
        await Finish("answer two");
        Assert.Equal(CarriedOut, (await rig.MoveTo(id, new(Rig.Provider, "model-that-ran", "low"))).Reply!.Message.Kind);
        await Speak("third words");
        await rig.Ran(id, 3);
        builder.Current.Report(new Report.ActProposed(new(1, 3, "q"), ActClass.Door, Session.Ask,
            JsonSerializer.Serialize(new { text = "Does it hold?", role = "reviewer" })));
        var asked = (await rig.Until(m => m.Message.Kind == Requested && Rig.Body(m)["parent"]?["session"]?.GetValue<string>() == id))[^1].Message.Subject;
        await Finish("I wait");
        await rig.Ran(asked, 1);
        reviewer.Current.Text("It holds.");
        reviewer.Current.End("yielded");
        await rig.Ran(id, 4);
        await Finish("answer four");
        await rig.Stop();

        await Parallel.ForEachAsync(Enumerable.Range(began, rig.Store.Commits.Count - began + 1), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (cut, _) =>
        {
            var found = await AfterAsync(rig, id, cut, leased);
            Assert.True(found.Length == 0, $"After commit {cut} [{string.Join(", ", rig.Store.Commits.ElementAt(cut - 1).Messages.Select(m => m.Message.Kind))}]: {found}");
        });
    }

    /// <summary>What went wrong with the conversation after that commit was the last on the disk, nothing where all is well.</summary>
    static async Task<string> AfterAsync(Rig rig, string id, int cut, bool leased)
    {
        var goesOn = new Scripted(Rig.Provider, handsBack: false, resumes: true, midTurn: true)
            { Adjusting = (_, _) => Task.FromResult(true), Saying = (_, _) => "carried on" };
        await using var again = await rig.Lost(cut, goesOn, new Scripted("second", handsBack: false, resumes: true) { Saying = (_, _) => "It holds." });
        async Task<bool> Rests()
        {
            while (true)
            {
                // Take the watermark first so a commit during the fold also wakes this reader.
                var through = again.Store.Load().LastSeq;
                if (Folded(again).Sessions.Values.All(s => s.Ended || s is { State: SessionState.WaitingOnPerson, Waiting.IsEmpty: true, Questions.IsEmpty: true, Open.IsEmpty: true }
                    && !s.OpenOffers.Any())) return true;
                try { await again.Until(_ => true, through); }
                catch (OperationCanceledException) { return false; }
            }
        }
        if (!await Rests()) return "it never came to rest";
        if ((await again.Call(Say, id, "words after")).Reply?.Message is not { Kind: CarriedOut }) return "it took no more words";
        if (!await Rests()) return "it never came to rest after more words";

        var s = Folded(again).Sessions[id];
        var wrong = new List<string>();
        var directions = s.Entries.Where(e => e.FromPerson || e.Kind == Entry.Brief).ToArray();
        var continued = s.Entries.Where(e => e.Kind == Entry.Continue).ToArray();
        foreach (var said in directions)
        {
            // Words the program may have had when the power went are for the person to say again. A task goes on with them by itself.
            var unheard = s.Offers.TryGetValue(said.N, out var offer) && offer.Outcome == OfferOutcome.Unconfirmed;
            if (s.Delivered.Count(n => n == said.N) != (unheard ? 0 : 1)) wrong.Add($"'{said.Text}' reached the agent {s.Delivered.Count(n => n == said.N)} times");
            if (continued.Count(e => e.Text.Contains(said.Text)) != (unheard && leased ? 1 : 0)) wrong.Add($"'{said.Text}' was passed on wrongly");
        }
        if (directions.DistinctBy(e => e.Text).Count() != directions.Length) wrong.Add("something is on record twice");
        if (s.Entries.Count(e => e.Kind == Entry.Answer) > 1) wrong.Add("the colleague's answer came twice");
        if (Folded(again).Sessions.Values.Count(c => c.Parent?.Session == id) > 1) wrong.Add("a colleague was asked twice");
        if (continued.Length > 1) wrong.Add($"it was told to go on {continued.Length} times");
        var effort = again.Record().Any(Rig.Written(Moved, id)) ? "low" : "high";
        if (goesOn.Starts.Any(start => start.Cast.Effort != effort)) wrong.Add($"it did not go on at {effort}");
        if (goesOn.Starts.Any(start => start.Folder != goesOn.Starts.First().Folder)) wrong.Add("it changed its folder");
        return string.Join("; ", wrong);
    }
}
