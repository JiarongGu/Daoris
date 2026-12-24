using Daoris.Extension;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Example.Daybook.Tests;

public sealed class DaybookTests
{
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(1), Never = TimeSpan.FromDays(1);

    [Fact]
    public async Task A_new_conversation_starts_with_the_persons_note_and_one_opened_from_another_does_not_get_it_twice()
    {
        await using var bench = await Bench.OpenAsync(settings: new("Answer in one paragraph.", Never));
        Assert.Equal("Answer in one paragraph.\n\nPlan the trip", await bench.BeginAsync("Plan the trip"));
        Assert.Equal("And the way back?", await bench.BeginAsync("And the way back?", Attrs.None.With("from", "a")));

        // A slip in the file costs the note and nothing else.
        bench.Write("{ \"note\": ");
        Assert.Equal("Plan the trip", await bench.BeginAsync("Plan the trip"));
        Assert.Contains("daybook.json cannot be read", (await bench.ToldAsync(ExtensionProtocol.Status, m => m.Text!.Contains("cannot"))).Text);
    }

    [Fact]
    public async Task What_was_finished_is_answered_until_a_page_has_it_and_the_next_page_holds_only_what_came_after()
    {
        await using var bench = await Bench.OpenAsync(settings: new(Every: Soon));
        await bench.FinishAsync("a", "Three days\nin the hills");
        var first = await bench.ToldAsync(Daybook.Written);
        Assert.EndsWith("Z Three days in the hills", File.ReadAllText(Path.Combine(bench.Pages, first.Subject)));
        Assert.Equal("", (await bench.AskAsync()).Reply!.Message.Text);

        await bench.FinishAsync("b", "Take the train");
        var second = await bench.ToldAsync(Daybook.Written);
        Assert.NotEqual(first.Subject, second.Subject);
        Assert.EndsWith("Z Take the train", File.ReadAllText(Path.Combine(bench.Pages, second.Subject)));
        Assert.DoesNotContain("hills", File.ReadAllText(Path.Combine(bench.Pages, second.Subject)));
    }

    [Fact]
    public async Task A_page_that_cannot_be_written_now_is_said_and_loses_nothing()
    {
        await using var bench = await Bench.OpenAsync(settings: new(Every: Soon));
        Directory.Delete(bench.Pages, recursive: true);
        File.WriteAllText(bench.Pages, "in the way");
        await bench.FinishAsync("a", "Three days");
        await bench.ToldAsync(ExtensionProtocol.Status, m => m.Text!.Contains("could not be written"));
        Assert.EndsWith("Z Three days", (await bench.AskAsync()).Reply!.Message.Text);
    }

    [Fact]
    public async Task It_knows_again_what_it_knew_when_it_is_opened_again_and_after_a_restart()
    {
        var bench = await Bench.OpenAsync(settings: new(Every: Never));
        await bench.FinishAsync("a", "Three days");
        await bench.ToldAsync(ExtensionProtocol.Status, m => m.Text!.StartsWith('1'));
        await bench.ReopenAsync();
        Assert.EndsWith("Z Three days", (await bench.AskAsync()).Reply!.Message.Text);

        await using var next = await Bench.OpenAsync(await bench.CloseAsync());
        Assert.EndsWith("Z Three days", (await next.AskAsync()).Reply!.Message.Text);
    }

    [Fact]
    public async Task Nobody_else_can_say_what_it_says_and_without_it_conversations_start_as_they_were_written()
    {
        await using var bench = await Bench.OpenAsync(settings: new("Be brief.", Never));
        Assert.Equal(Verdict.Denied, (await bench.ThePerson.SendAsync(new(Daybook.Written, "forged.md") { Body = "1" })).Verdict);
        Assert.Equal(Verdict.Denied, (await bench.TheRuntime.SendAsync(new(Daybook.Due, "page"))).Verdict);

        await bench.Service.DisposeAsync();
        Assert.Equal("Plan the trip", await bench.BeginAsync("Plan the trip"));
    }
}
