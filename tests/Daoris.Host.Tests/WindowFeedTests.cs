using Daoris.Runtime;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

public sealed class WindowFeedTests
{
    [Fact]
    public async Task Listener_cancellation_cannot_replace_the_host_fault_and_a_listener_fault_also_surfaces()
    {
        var failure = new IOException("record lost");
        var cancelled = Task.FromCanceled(new CancellationToken(true));
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() =>
            WindowFeed.DrainAsync(Task.FromException(failure), () => cancelled)));
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() =>
            WindowFeed.DrainAsync(Task.CompletedTask, () => Task.FromException(failure))));
    }

    [Fact]
    public void Closing_during_paint_discards_the_change_even_before_listener_cancellation()
    {
        using var closing = new CancellationTokenSource();
        using var listener = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        var change = new ChangeMsg(2, [], []);
        var sent = new List<ChangeMsg>();
        void Paint() => Listener.Paint(listener.Token, closing.Token, () => change, sent.Add);
        Paint();
        using var later = closing.Token.Register(Paint);
        Listener.Paint(listener.Token, closing.Token, () =>
        {
            closing.Cancel();
            return change;
        }, sent.Add);
        Assert.Same(change, Assert.Single(sent));
    }

    [Fact]
    public void Loss_reaches_the_quitting_caller_or_the_last_eight_revisions_on_the_page()
    {
        var sent = new List<WindowStatus>();
        var feed = new WindowFeed(sent.Add, _ => Assert.Fail());
        var loss = new RuntimeService.RestartRequired("7", new IOException("record lost"));
        Assert.Same(loss, Assert.Throws<RuntimeService.RestartRequired>(() => feed.Report(loss, new(true))));
        Assert.Empty(sent);
        for (int i = 0; i < 40; i++) feed.Report(loss, default);
        var notice = sent.Last().Restart!;
        Assert.Equal(WindowFeed.Describe(loss), notice.Text);
        Assert.Contains("7", notice.Text);
        Assert.Contains("record lost", notice.Text);
        Assert.Equal(sent.TakeLast(8).Select(s => s.Revision), notice.Previous!.Select(n => n.Revision).Append(notice.Revision));
        Assert.Equal(sent.Count, sent.Select(s => s.Revision).Distinct().Count());
        Assert.All(notice.Previous!, n => Assert.Equal(notice.Text, n.Text));
    }
}
