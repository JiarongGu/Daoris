using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

// What a session was given lies in its own folder, at the place the record names, however often it is started again (note 103).
public sealed class PlacingTests
{
    const string Work = "/work/w";
    static readonly byte[] Table = [0x50, 0x4B, 3, 4, .. Enumerable.Range(0, 300).Select(n => (byte)(n * 7))];

    static Scripted Talks() => new(Rig.Provider, handsBack: false);

    static async Task<KeptFile> Keep(Rig rig, string name, byte[] content) =>
        await KeptFile.KeepAsync(new HalClient(rig.Window), Rig.Home, name, content, rig.Clock.Now + FakeClock.Lease, Patience.Token);

    static async Task<string> Begin(Rig rig, string brief, params KeptFile[] files)
    {
        await rig.Files.CreateFolderAsync(FilePath.Parse(Work));
        var start = rig.Starting(brief, folder: Work);
        if (KeptFile.Write(files) is { } given) start = start with { Attrs = start.Attrs.With(FilesAttr, given) };
        var answer = await rig.Window.CallAsync(start).WaitAsync(Patience.Token);
        return ((Value.Text)answer.Reply!.Message.Attrs["session"]!).V;
    }

    static Task<byte[]?> Held(Rig rig, KeptFile file) => rig.Files.ReadAsync(FilePath.Parse(Work) / file.Place).AsTask();

    [Fact]
    public async Task A_file_lies_in_the_agents_folder_as_it_was_given_and_a_later_life_puts_a_changed_copy_right()
    {
        var driver = Talks();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        var table = await Keep(rig, "第三季度.xlsx", Table);
        var id = await Begin(rig, "Read the table.", table);
        var told = await rig.Input(id, 1, driver);
        Assert.StartsWith($"Read the table.\n[file 第三季度.xlsx] {table.Place}\n", told.Text);
        Assert.Null(told.Images);
        Assert.Equal(Table, await Held(rig, table));
        // The project's version control never takes it up.
        Assert.Equal("*\n"u8.ToArray(), await rig.Files.ReadAsync(FilePath.Parse(Work) / ".daoris/.gitignore"));

        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Files.WriteWholeAsync(FilePath.Parse(Work) / table.Place, "changed"u8.ToArray());
        var again = Talks();
        await using var next = await rig.Restart(again);
        await next.SayAndRun(id, "Read it once more.", 2);
        Assert.DoesNotContain(table.Place, again.Turns.Last().Input.Text);
        Assert.Equal(Table, await Held(next, table));
    }

    [Fact]
    public async Task A_batch_names_the_shared_folder_once_and_each_file_and_its_reading_unambiguously()
    {
        var driver = Talks();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        var first = await Keep(rig, "price list.xlsx.old", Table);
        var other = await Keep(rig, "price list.xlsx", Table);
        var reading = await Keep(rig, "prices.md", "Tea | 30"u8.ToArray());
        var last = await Keep(rig, "price list.xlsx", "Tea | 40"u8.ToArray());
        var id = await Begin(rig, "Compare.", first, other with { Reading = reading.Path }, last, last with { Name = "Today" });
        var told = (await rig.Input(id, 1, driver)).Text;
        const string prefix = ".daoris/attachments/";
        Assert.Single(told.Split(prefix).Skip(1));
        Assert.Contains("\n" + first.Place[prefix.Length..] + "\n", told);
        Assert.Contains("\n" + other.Place[prefix.Length..] + "\n", told);
        Assert.Contains(reading.Place[prefix.Length..], told);
        Assert.Contains("\n" + last.Place[prefix.Length..] + "\n", told);
        Assert.Contains("Today", told);
        Assert.Equal(Table, await Held(rig, other));
        Assert.Equal("Tea | 40"u8.ToArray(), await Held(rig, last));
    }

    [Theory]
    [InlineData("list.xlsx", 1)]
    [InlineData("prices.xlsx", 2)]
    public async Task Repeated_mentions_of_an_original_keep_the_readable_copy_and_each_name(string name, int count)
    {
        var driver = Talks();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        var table = await Keep(rig, "list.xlsx", Table);
        var text = await Keep(rig, "list.xlsx.md", "Tea | 30"u8.ToArray());
        var id = await Begin(rig, $"Read {table.Place}.", table, table with { Name = name, Reading = text.Path });
        var told = await rig.Input(id, 1, driver);
        Assert.Contains(text.Place, told.Text);
        Assert.Equal(count, told.Files!.Count);
        Assert.Null(told.Images);
        Assert.Equal(Table, await Held(rig, table));
        Assert.Equal("Tea | 30"u8.ToArray(), await Held(rig, text));
    }

    [Fact]
    public async Task A_picture_is_shown_in_its_smaller_copy_and_one_too_many_is_still_in_the_folder()
    {
        byte[] Png(int size) => [0x89, 0x50, 0x4E, 0x47, .. new byte[size - 4]];
        var driver = Talks();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        var small = await Keep(rig, "roof.small.png", Png(40));
        var roof = await Keep(rig, "roof.bmp", "BM and so on"u8.ToArray()) with { Shown = small.Path };
        var huge = await Keep(rig, "wall.png", Png((5 << 20) + 1));
        var id = await Begin(rig, "Look.", roof, huge);
        var told = await rig.Input(id, 1, driver);
        var shown = Assert.Single(told.Images!);
        Assert.Equal(("roof.bmp", "image/png", $"{Work}/{KeptFile.Placed}/{small.Path}", 40), (shown.Name, shown.Type, shown.Path, shown.Bytes.Length));
        Assert.Equal("BM and so on"u8.ToArray(), await Held(rig, roof));
        Assert.Equal((5 << 20) + 1, (await Held(rig, huge))!.Length);
    }

    [Fact]
    public async Task A_file_that_cannot_be_put_there_is_told_and_the_turn_goes_on_with_the_others()
    {
        var driver = Talks();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        var table = await Keep(rig, "table.xlsx", Table);
        var id = await Begin(rig, "Read both.", new KeptFile("gone.docx", "attachments/none/gone.docx", 9), table);
        var told = (await rig.Input(id, 1, driver)).Text;
        Assert.Contains("[gone.docx could not be put in your folder]", told);
        Assert.DoesNotContain("[table.xlsx could not", told);
        Assert.Equal(Table, await Held(rig, table));
    }

    [Fact]
    public async Task What_an_agent_hands_on_is_kept_as_it_was_then_and_a_name_it_does_not_have_keeps_nothing()
    {
        var driver = Talks();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver);
        var id = await Begin(rig, "Write.");
        await rig.Ran(id, 1);
        await rig.Files.CreateFolderAsync(FilePath.Parse(Work) / "out");
        await rig.Files.WriteWholeAsync(FilePath.Parse(Work) / "out/plan.docx", Table);
        async Task<Message> Ask(params string[] names) => (await rig.Work.CallAsync(new(RuntimeProtocol.Keep, id)
            { Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(names) }).WaitAsync(Patience.Token)).Reply!.Message;
        var kept = Assert.Single(KeptFile.Read((await Ask("out/plan.docx")).Body));
        Assert.Equal(("out/plan.docx", (long)Table.Length), (kept.Name, kept.Bytes));
        await rig.Files.WriteWholeAsync(FilePath.Parse(Work) / "out/plan.docx", "rewritten"u8.ToArray());
        Assert.Equal(Table, await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / kept.Path));
        foreach (var name in (string[])["out/none.docx", "../secret", "/etc/hosts"])
        {
            var refused = await Ask("out/plan.docx", name);
            Assert.Equal(Refused, refused.Kind);
            Assert.Contains(name, refused.Text);
        }
    }

    [Theory]
    [InlineData("lapse")]
    [InlineData("restart")]
    [InlineData("quit")]
    public async Task An_answer_the_record_could_not_take_in_time_is_given_again_and_never_ends_the_runtime(string then)
    {
        var policy = new Policy(Rig.Ending);
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), policy, [WaitFixture.Held()], runtimeLease: policy.Backoff);
        var id = await Begin(rig, "Write.");
        await rig.Ran(id, 1);
        await rig.Files.WriteWholeAsync(FilePath.Parse(Work) / "plan.docx", Table);
        var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(m => m.Message is { Kind: Done, Text: RuntimeService.RecordedResult })) return;
            if (then == "lapse") rig.Store.Writing = null;
            refused.TrySetResult();
            throw new Rig.Recorded.Busy();
        };
        // Only the window may ask again by key after a restart.
        Task<Answer> Ask(Rig at) => at.Window.CallAsync(new(RuntimeProtocol.Keep, id)
            { Request = true, Key = "keep", Deadline = at.Clock.Now + FakeClock.Lease, Body = """["plan.docx"]""" });
        async Task Kept(Task<Answer> answer) =>
            Assert.Equal("plan.docx", Assert.Single(KeptFile.Read((await answer.WaitAsync(Patience.Token)).Reply!.Message.Body)).Name);
        var asked = Ask(rig);
        await refused.Task.WaitAsync(Patience.Token);
        if (then == "quit")
        {
            await rig.Call(Context, id);
            await rig.Stop();
            return;
        }
        if (then == "lapse")
        {
            await rig.PastLease(id, policy.Backoff);
            await Kept(asked);
            return;
        }
        rig.Service.LifeOf(id)!.Cancel();
        await rig.Ran(id, 2);
        rig.Service.LifeOf(id)!.Cancel();
        await rig.ExpectRestart();
        rig.Store.Writing = null;
        await using var again = await rig.Restart(quit: true);
        await Kept(Ask(again));
    }

    [Fact]
    public async Task The_same_file_is_kept_once_under_a_name_every_system_takes_and_nothing_else_of_the_home_can_be_named()
    {
        await using var rig = await Rig.Open(new Policy(Rig.Ending), Talks());
        var first = await Keep(rig, "a:b?.xlsx", Table);
        Assert.Equal(("a:b?.xlsx", Table.Length), (first.Name, first.Bytes));
        Assert.EndsWith("/a_b_.xlsx", first.Path);
        Assert.Equal(first, await Keep(rig, "a:b?.xlsx", Table));
        Assert.NotEqual(first.Path, (await Keep(rig, "a:b?.xlsx", [.. Table, 1])).Path);
        Assert.EndsWith("/_con.txt", (await Keep(rig, "con.txt", Table)).Path);
        foreach (var path in (string[])["machine.json", "attachments/x", "attachments/../machine.json", "/attachments/x/y", "admission/x/costs.json"])
            Assert.False(KeptFile.Names(path), path);
        // Two names for the same bytes stay two files to whoever is given them.
        Assert.Equal(["a", "b"], KeptFile.Read(KeptFile.Write([first with { Name = "a" }, first with { Name = "b" }, first with { Name = "a" }])).Select(f => f.Name));
    }
}
