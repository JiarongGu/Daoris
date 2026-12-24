using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Host.Tests;

// The files a person gives, from the page to whoever works with them (note 103).
public sealed class MaterialTests : WorkFixture
{
    static object[] With(KeptFile file) => [new { name = file.Name, text = "", file }];

    [Fact]
    public async Task An_original_reaches_the_writer_and_its_reader_byte_for_byte_and_a_change_brings_both_its_new_version()
    {
        byte[] first = [0x50, 0x4B, 3, 4, .. Enumerable.Range(0, 999).Select(n => (byte)(n * 13))], second = [.. first, 0, 255];
        var window = await TwoMakers();
        var given = await Give(window, "第三季度 报表.xlsx", first);
        var text = "Tea | 30"u8.ToArray();
        var rendition = await Give(window, given.Name + ".md", text);
        given = given with { Reading = rendition.Path };
        Assert.Equal(("第三季度 报表.xlsx", (long)first.Length), (given.Name, given.Bytes));
        var (written, read) = ((byte[]?)null, (byte[]?)null);
        var (forWriter, forReader) = ((byte[]?)null, (byte[]?)null);
        alpha.HandBackText = () => { written = Held(alpha, given.Place); forWriter = Held(alpha, rendition.Place); return Notice; };
        beta.HandBackText = () => { read = Held(beta, given.Place); forReader = Held(beta, rendition.Place); return Pass; };

        var row = "task/" + (await Press(window, "home", "open", new { brief = Words, materials = With(given) })).TaskId;
        var done = await Shown(window, row, t => t.Outcome?.Key == "views.record.done");
        Assert.All([written, read], held => Assert.Equal(first, held));
        Assert.All([forWriter, forReader], held => Assert.Equal(text, held));
        Assert.All(new[] { alpha, beta }, agent => Assert.Contains(rendition.Place, agent.Turns.Last().Input.Text));
        var shown = Assert.Single(done.Task!.Materials);
        Assert.Equal((given.Name, 1, given.Path), (shown.Name, shown.Revision, shown.File!.Path));
        // The person opens it from the task, whatever became of the folders it was used in.
        var saved = await Press(window, row, "inspect", new { mode = "save", path = given.Place });
        Assert.Equal(first, Convert.FromBase64String(saved.Page!.Data!.Split(',')[1]));

        var older = given.Place;
        given = await Give(window, given.Name, second);
        Assert.Null((await Decide(window, row, "redirect", "done", new { text = Change, materials = With(given) })).Reply.Refusal);
        await Shown(window, row, t => t.Outcome?.Key == "views.record.done" && t.Result is { Changes: 1 } && t.Materials.Single().Revision == 2);
        Assert.All([written, read], held => Assert.Equal(second, held));
        foreach (var said in (string[])[alpha.Turns.Last().Input.Text, beta.Turns.Last().Input.Text])
        {
            Assert.Contains($"Open the file at {given.Place}", said);
            Assert.DoesNotContain(older, said);
            Assert.DoesNotContain(rendition.Place, said);
        }
    }

    [Fact]
    public async Task A_file_whose_beginning_the_host_no_longer_has_is_asked_for_again_and_no_part_can_reach_past_its_end()
    {
        var window = await Interactive();
        async Task<string?> Part(int offset, int total, string? data = "AAAA") =>
            (await Press(window, "attachments", "keep", new { upload = "u", name = "plan.pdf", offset, total, data })).Refusal?.Words.Key;
        Assert.Equal("views.fileCut", await Part(3, 9));
        Assert.Equal("views.fileCut", await Part(0, 2));
        Assert.Equal("views.badFile", await Part(0, 3, "not!base64"));
        Assert.Null(await Part(0, 6));
        // The answer to a part can be lost, so the page can send it again.
        Assert.Null(await Part(0, 6));
        Assert.Null(await Part(3, 6));
    }

    [Theory]
    [InlineData("session/8", "send")]
    [InlineData("home", "start")]
    [InlineData("home", "open")]
    [InlineData("task/7", "redirect")]
    public void A_kept_file_goes_with_a_press_by_the_name_the_person_gave_it_and_nothing_else_of_the_home_can(string row, string verb)
    {
        (Message? Request, Views.PressReply? Error) Asked(string path) => Presses.Request(new(row, 1, verb, JsonSerializer.SerializeToElement(new
        {
            role = "editor", folder = "/work", text = "Check", brief = "Check",
            materials = new object[] { new { name = "表.xlsx", text = "", file = new { name = "a", path, bytes = 3 } }, new { name = "note.txt", text = "late" } },
        }), "letter"), default);
        var request = Asked("attachments/ab/_.xlsx").Request!;
        var file = Assert.Single(KeptFile.Of(request));
        Assert.Equal(("表.xlsx", ".daoris/attachments/ab/_.xlsx"), (file.Name, file.Place));
        Assert.Contains("late", request.Body);
        foreach (var path in (string[])["attachments/../machine.json", "machine.json", "C:/profiles/x", "attachments/ab"])
            Assert.Equal("views.badFile", Asked(path).Error?.Refusal?.Words.Key);
    }
}
