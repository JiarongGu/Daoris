using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using Xunit.Abstractions;

namespace Daoris.Example.Scribe.Tests;

public sealed class ConversationTests(ITestOutputHelper output) : IAsyncLifetime
{
    readonly Bench bench = new(output);
    string Outline => Path.Combine(bench.Folder, "outline.md");

    public Task InitializeAsync() => File.WriteAllTextAsync(Path.Combine(bench.Folder, "访谈.md"), "# 开场\n你好\n# 结论\n先做小的\n");
    public Task DisposeAsync() => bench.DisposeAsync().AsTask();

    [Fact]
    public async Task It_asks_what_it_needs_then_hands_back_a_file_and_ends_by_itself()
    {
        await bench.OpenAsync(bench.Role);
        await bench.Say("你好");
        Assert.EndsWith("?", await bench.Says());
        await bench.EndsTurn("yielded");

        await bench.Say("请看 访谈.md");
        await bench.Wants(ActClass.Read, "访谈.md");
        await bench.Wants(ActClass.Write, "outline.md");
        var back = await bench.HandsBack();
        Assert.Equal("outline.md", Assert.Single(back.Files!).Path);
        Assert.Equal("## 访谈.md\n4 lines\n- 开场\n- 结论\n", await File.ReadAllTextAsync(Outline));
        await bench.Says();
        await bench.EndsTurn("yielded");

        Assert.Equal(("closed", 0), await bench.CloseAsync() is var end ? (end.Reason, end.Exit) : default);
        Assert.Equal(ExitKind.Finished, (await bench.Ended).Kind);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task What_it_may_not_write_it_hands_back_in_words(bool readOnly)
    {
        await bench.OpenAsync(bench.Role with { ReadOnly = readOnly });
        await bench.Say("访谈.md");
        await bench.Wants(ActClass.Read, "访谈.md");
        if (!readOnly)
        {
            await bench.Wants(ActClass.Write, "outline.md", refusal: "this folder is not yours");
            Assert.Contains("this folder is not yours", await bench.Says());
        }
        var back = await bench.HandsBack();
        Assert.Contains("- 结论", back.Input);
        Assert.Null(back.Files);
        Assert.False(File.Exists(Outline));
    }

    [Fact]
    public async Task It_goes_on_from_the_work_of_another_maker()
    {
        await bench.OpenAsync(bench.Role with { Plain = "[brief]\nOutline 访谈.md\n\n[text]\nI have not begun." });
        await bench.Say("Go on.");
        await bench.Wants(ActClass.Read, "访谈.md");
    }

    [Fact]
    public async Task An_interrupt_ends_the_turn_and_the_conversation_goes_on()
    {
        await bench.OpenAsync(bench.Role);
        await bench.Say("访谈.md");
        await bench.Next<Report.ActProposed>();
        await bench.Interrupt();
        await bench.EndsTurn("interrupted");
        await bench.Say("访谈.md");
        await bench.Wants(ActClass.Read, "访谈.md");
    }

    [Fact]
    public async Task A_result_that_does_not_fit_goes_back_to_it_with_the_reason()
    {
        await bench.OpenAsync(bench.Role with
        {
            ReadOnly = true,
            Doors = bench.Role.Doors.SetItem(RuntimeProtocol.HandBackDoor, Bench.HandBack(_ => throw new JsonException("say who it is for"))),
        });
        await bench.Say("访谈.md");
        await bench.Wants(ActClass.Read, "访谈.md");
        Assert.Contains("say who it is for", await bench.Says());
        await bench.EndsTurn("yielded");
    }

    [Fact]
    public async Task A_stray_line_is_told_and_ends_nothing()
    {
        await bench.OpenAsync(bench.Role with { Env = bench.Role.Env.Add("NODE_OPTIONS", "--import=data:text/javascript,console.log(`warming_up`)") });
        Assert.Equal("warming_up", (await bench.Next<Report.Malformed>()).Raw);
        await bench.Say("你好");
        await bench.Says();
    }

    [Fact]
    public async Task A_program_that_dies_is_told_and_closing_it_waits_for_nothing()
    {
        await bench.OpenAsync(bench.Role);
        await bench.Say("访谈.md");
        await bench.Next<Report.ActProposed>();
        bench.Kill();
        Assert.Equal(ExitKind.Killed, (await bench.Ended).Kind);
        Assert.Equal("end of stream", (await bench.CloseAsync()).Reason);
    }
}
