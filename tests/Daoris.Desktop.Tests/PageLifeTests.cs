using Daoris.Testing;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Daoris.Desktop.Tests;

/// <summary>When the window goes on after a part of its web view failed, and what a pressed link may start. No window opens.</summary>
public sealed class PageLifeTests
{
    readonly FakeClock clock = new();
    int asked, ended;
    string? why;
    PageLife Life() => new(act => act(), () => asked++, lost => { ended++; why = lost.Why.Key; }, clock);

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.UtilityProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.SandboxHelperProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.FrameRenderProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)]
    [InlineData(CoreWebView2ProcessFailedKind.UnknownProcessExited)]
    public void A_failure_the_page_survives_ends_nothing(CoreWebView2ProcessFailedKind kind)
    {
        using var life = Life();
        life.Failed(kind);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal((0, 0), (asked, ended));
    }

    [Fact]
    public void A_page_that_is_loaded_again_goes_on_however_often()
    {
        using var life = Life();
        for (var i = 0; i < 3; i++)
        {
            life.Failed(CoreWebView2ProcessFailedKind.RenderProcessExited);
            clock.Now += PageLife.Wait / 2;
            life.Loading(packaged: true);
            clock.Now += PageLife.Wait * 2;
        }
        Assert.Equal((0, 0), (asked, ended));
    }

    [Fact]
    public void A_page_nobody_loads_is_asked_for_again_and_ends_the_app_only_when_it_stays_away()
    {
        using var life = Life();
        life.Failed(CoreWebView2ProcessFailedKind.RenderProcessExited);
        clock.Now += PageLife.Wait;
        Assert.Equal((1, 0), (asked, ended));
        life.Loading(packaged: true);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal((1, 0), (asked, ended));
        life.Failed(CoreWebView2ProcessFailedKind.RenderProcessExited);
        clock.Now += PageLife.Wait * PageLife.Tries;
        Assert.Equal((1 + PageLife.Tries, 0), (asked, ended));
        clock.Now += PageLife.Wait;
        Assert.Equal((1 + PageLife.Tries, 1), (asked, ended));
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void A_page_that_fails_right_after_every_load_does_not_go_round_forever()
    {
        using var life = Life();
        for (var i = 0; i <= PageLife.Tries; i++)
        {
            life.Loading(packaged: true);
            clock.Now += TimeSpan.FromSeconds(2);
            life.Failed(CoreWebView2ProcessFailedKind.RenderProcessExited);
            clock.Now += PageLife.Wait;
        }
        Assert.Equal((PageLife.Tries, 1), (asked, ended));
    }

    [Fact]
    public void A_page_that_never_speaks_is_loaded_again_and_ends_the_app_when_it_stays_silent()
    {
        using var life = Life();
        life.Loading(packaged: false);   // from a page server that did not answer
        for (var i = 0; i <= PageLife.Tries; i++)
        {
            Assert.Equal((i, 0), (asked, ended));
            life.Loading(packaged: true);
            life.Loaded();
            clock.Now += PageLife.Wait;
        }
        Assert.Equal((PageLife.Tries, 1, "views.pageSilent"), (asked, ended, why));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_page_that_speaks_is_left_alone_and_may_ask_for_files_that_never_were(bool early)
    {
        using var life = Life();
        life.Loading(packaged: true);
        if (early) life.Spoke();
        life.Loaded();
        life.Spoke();
        life.Missing("page/sketch.js");
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal((0, 0), (asked, ended));
    }

    [Fact]
    public void A_last_word_of_a_page_that_is_gone_does_not_stop_the_wait_for_it()
    {
        using var life = Life();
        life.Loading(packaged: true);
        life.Failed(CoreWebView2ProcessFailedKind.RenderProcessExited);
        life.Spoke();
        clock.Now += PageLife.Wait;
        Assert.Equal((1, 0), (asked, ended));
    }

    [Fact]
    public void A_page_that_lacks_what_it_starts_from_ends_the_app_once_and_at_once()
    {
        using var life = Life();
        life.Loading(packaged: true);
        life.Missing("page/assets/index.css");
        life.Missing("page/assets/index.js");
        life.Loaded();
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal((0, 1, "views.fileMissing"), (asked, ended, why));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("page/main.tsx")]
    public void A_page_a_developer_serves_may_be_broken_for_as_long_as_it_has_a_renderer(string? lacks)
    {
        using var life = Life();
        life.Loading(packaged: false);
        if (lacks is not null) life.Missing(lacks);
        life.Loaded();
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal((0, 0), (asked, ended));
        life.Failed(CoreWebView2ProcessFailedKind.RenderProcessExited);
        clock.Now += PageLife.Wait * (PageLife.Tries + 1);
        Assert.Equal((PageLife.Tries, 1), (asked, ended));
    }

    [Fact]
    public void A_browser_that_is_gone_ends_the_app_at_once()
    {
        using var life = Life();
        life.Failed(CoreWebView2ProcessFailedKind.BrowserProcessExited);
        Assert.Equal((0, 1), (asked, ended));
    }

    [Theory]
    [InlineData("https://example.test/a?b=1", "https://example.test/a?b=1")]
    [InlineData("mailto:hall@example.test?subject=Saturday", "mailto:hall@example.test?subject=Saturday")]
    [InlineData("file:///C:/Windows/notepad.exe", null)]
    [InlineData("ms-settings:display", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("docs/plan.md", null)]
    public void A_link_opens_a_page_or_a_letter_and_nothing_else(string address, string? opens) => Assert.Equal(opens, MainForm.Outside(address));
}
