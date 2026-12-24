using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

// An agent has the beginning of something long and can go back to the original for one line of it (note 177).
public sealed class SourceTests
{
    const string Door = "read_source";

    [Fact]
    public async Task A_plain_handover_can_check_the_middle_of_a_shortened_call_and_result_without_copying_either()
    {
        var first = Held();
        var reader = new Scripted("second", handsBack: false, plain: true, model: "asked");
        await using var rig = await Rig.Open(Next("""{"provider":"second","model":"asked"}"""), null, first, reader);
        var id = await rig.Running();
        await rig.Files.CreateFolderAsync(FilePath.Parse(first.Starts.Single().Folder));
        var write = new ActId(1, 1, "write");
        var padding = new string('w', 14000);
        var input = padding + "\nwhich words went in";
        var output = padding + "\nwhich words came back";
        first.Current.Report(new Report.ActProposed(write, ActClass.Write, null, input));
        first.Current.Report(new Report.ActDone(write, output));
        await rig.Yield(id, first.Current, "ready");
        reader.Tools =
        [
            (Door, new { source = Original.Of(input).Path, line = 2, lines = 1 }),
            (Door, new { source = Original.Of(output).Path, line = 2, lines = 1 }),
        ];
        var moved = await rig.Call(Move, id);
        Assert.Equal(CarriedOut, moved.Reply?.Message.Kind);
        await rig.Ran(id, 2);
        var start = Assert.Single(reader.Starts);
        Assert.Contains("read_source", start.Plain);
        Assert.DoesNotContain("which words", start.Plain);
        foreach (var (text, index) in new[] { (input, 0), (output, 1) })
        {
            var path = Original.Of(text);
            Assert.Contains(path.Path, start.Plain);
            Assert.Null(await rig.Files.ReadAsync(FilePath.Parse(start.Folder) / path.Place));
            Assert.Contains(text.Split('\n')[1], (await Read(rig, id, index)).Text);
        }
    }

    // What a build printed: too long for an entry, with the one line that matters far down.
    static readonly string Printed = string.Concat(Enumerable.Range(1, 6000).Select(n =>
        n == 4711 ? "src/Quay.cs(88,14): error QX204: 'Tide' is not a unit\n" : $"[{n:0000}] compiled harbour/part-{n}.cs without a remark\n"));

    static async Task<(string? Kept, int Entry)> Built(Rig rig, string id)
    {
        var result = Rig.Body((await rig.Until(Rig.Written(ActOutcome, id)))[^1])["result"]!;
        return (result["kept"]?.GetValue<string>(), result["n"]!.GetValue<int>());
    }

    // How the call ended and the words of its answer, as the record and the agent have them.
    static async Task<(string End, string Text)> Read(Rig rig, string id, int call)
    {
        var outcome = Rig.Body((await rig.Until(m => Rig.Written(ActOutcome, id)(m) && Rig.Body(m)["act"]!["id"]!.GetValue<string>() == $"tool-{call}"))[^1]);
        return (outcome["end"]!.GetValue<string>(), outcome["result"]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_next_maker_finds_a_line_of_an_output_it_was_only_given_the_beginning_of()
    {
        var builder = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run], output: Printed);
        var other = new Scripted("second", handsBack: false);
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        var (kept, entry) = await Built(rig, id);
        // It had all of it itself, so there is nothing for it to go back to.
        Assert.DoesNotContain(Door, builder.Starts.Single().Doors.Keys);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        other.Tools =
        [
            (Door, new { source = $"[kept] {kept}", find = "error qx" }), (Door, new { source = $"{entry}", line = 4710, lines = 3 }),
            (Door, new { source = kept, lines = 100_000 }),
        ];
        Assert.Equal(CarriedOut, (await rig.Call(Move, id)).Reply?.Message.Kind);
        await rig.Ran(id, 2);

        var start = Assert.Single(other.Starts);
        var shown = start.Window.Single(e => e.Kept is not null);
        Assert.Equal(kept, shown.Kept);
        Assert.DoesNotContain("QX204", shown.Text);

        var (_, found) = await Read(rig, id, 0);
        Assert.Contains("4711\tsrc/Quay.cs(88,14): error QX204: 'Tide' is not a unit", found);
        var (_, around) = await Read(rig, id, 1);
        Assert.Contains("4710\t[4710] compiled harbour/part-4710.cs without a remark\n4711\tsrc/Quay.cs(88,14)", around);
        Assert.Contains("4712\t", around);
        Assert.DoesNotContain("4713\t", around);
        Assert.True(Encoding.UTF8.GetByteCount(found + around) < 1000, found + around);
        // The answer to the widest question is still held whole.
        Assert.InRange((await Read(rig, id, 2)).Text.Length, 10_000, Policy.WholeResult);

        await rig.Files.WriteWholeAsync(FilePath.Parse(Rig.Home) / kept!, Encoding.UTF8.GetBytes(Printed.Replace("QX204", "QX205")));
        other.Tools = [(Door, new { source = kept, find = "QX" })];
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), rig.Record().Last(Rig.Written(ActOutcome, id)).Seq);
        var said = await rig.SayAndRun(id, "look again", 3);
        var changed = Rig.Body((await rig.Until(Rig.Written(ActOutcome, id), said.Seq))[^1]);
        Assert.Equal("refused", changed["end"]!.GetValue<string>());
        Assert.Contains("no longer holds", changed["result"]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task What_another_session_has_opens_where_its_service_gave_it_and_never_where_words_name_it()
    {
        var builder = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run], output: "first\nthe tide turns at 07:35\nlast");
        var other = new Scripted("second", handsBack: false);
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var from = await rig.Running();
        var (_, entry) = await Built(rig, from);
        await rig.Until(Rig.Became(from, SessionState.WaitingOnPerson));
        var given = EntryOf(from, entry);
        var named = EntryOf(from, 1);
        string[] nothing = [named, EntryOf(from, 99), "results/other/1.txt", "../daoris.db"];
        other.Tools = [(Door, new { source = given, line = 2, lines = 1 }), .. nothing.Select(source => (Door, (object)new { source }))];
        var start = rig.Starting($"Go on. All of it is in {given} and in {named}.", new("second"), folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy")
            .With("sources", JsonSerializer.Serialize(new[] { new Source("tool", "tide/time", $"session:{from}") { Original = given } }, JsonSerializerOptions.Web)) })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject;
        Assert.Equal(("done", $"[{given}: lines 2 to 2 of 3]\n2\tthe tide turns at 07:35\n[more: read on from line 3]"), await Read(rig, id, 0));
        foreach (var call in Enumerable.Range(1, nothing.Length))
        {
            var (end, why) = await Read(rig, id, call);
            Assert.Equal("refused", end);
            Assert.Contains("you were given nothing", why);
        }
    }

    [Fact]
    public async Task The_text_taken_from_a_file_somebody_gave_is_read_by_the_line_and_the_file_itself_is_called_no_text()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        Task<KeptFile> Keep(string name, byte[] content) =>
            KeptFile.KeepAsync(new HalClient(rig.Window), Rig.Home, name, content, rig.Clock.Now + FakeClock.Lease, Patience.Token);
        var text = await Keep("list.xlsx.md", "Tea | 30\nSalt | 4\n"u8.ToArray());
        var table = await Keep("list.xlsx", [0x50, 0x4B, 3, 4, 0, 0]) with { Reading = text.Path };
        driver.Tools = [(Door, new { source = text.Place, find = "salt" }), (Door, new { source = table.Path })];
        var start = rig.Starting("Read the list.", folder: "/work/list");
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/list"));
        var id = (await rig.Window.CallAsync(start with { Attrs = start.Attrs.With(FilesAttr, KeptFile.Write([table])!) }).WaitAsync(Patience.Token)).Reply!.Message.Subject;

        Assert.Equal(("done", $"[{text.Path}: the lines of 2 that have it]\n2\tSalt | 4"), await Read(rig, id, 0));
        var (end, why) = await Read(rig, id, 1);
        Assert.Equal("refused", end);
        Assert.Contains("is not text", why);
    }

    [Fact]
    public void An_entry_shown_by_its_beginning_leads_to_the_whole_of_it_and_words_not_said_yet_to_nothing()
    {
        Entry result = new(4, Entry.ActResult, "all of it"), waits = new(6, Entry.Message, "not yet", From: Person);
        var session = new Session("s") { Entries = [result, result.Head(3) with { N = 5, Reference = 4 }, waits], Waiting = [6] };
        Sources.Location? Find(string address) => Sources.Find(session, address, _ => null);
        Assert.Equal("all of it", Find("5")!.Text);
        Assert.Equal("all of it", Find("4")!.Text);
        Assert.Null(Find("6"));
        Assert.Null(Find("7"));
    }
}
