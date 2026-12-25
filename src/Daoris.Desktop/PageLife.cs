using Daoris.Host;
using Microsoft.Web.WebView2.Core;

namespace Daoris.Desktop;

/// <summary>What a page that failed, or never came, means for the window. Chromium starts its helpers again by itself, a frame takes only itself along,
/// and a page that stopped answering while the machine was busy is alive. None of them ends anything. A page whose renderer is gone is loaded again at once by
/// Shenora, but not twice within a few seconds, which is just when a machine short of memory takes it away again. It is then asked for here, a while later. Ending
/// the window stops every agent at work, so that is left for when the page does not come back at all or the browser itself is gone: the Host never runs on behind
/// a window that nothing will be drawn in. The page beside the program cannot come at all when it lacks a file it starts from, and when it has them all but never
/// speaks it is asked for again in the same way. One from a developer's page server is broken now and then and says so itself, so neither is held against it.</summary>
sealed class PageLife(Action<Action> post, Action load, Action<WindowLostException> end, TimeProvider time) : IDisposable
{
    /// <summary>How long a page without a renderer waits for somebody to load it before it is asked for here. Longer than Shenora's own pause between two loads.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    /// <summary>A page that failed this long after the last time had come back in between.</summary>
    internal static readonly TimeSpan Stood = TimeSpan.FromMinutes(1);
    /// <summary>How often it is asked for here before it counts as lost.</summary>
    internal const int Tries = 3;

    ITimer? timer;
    int tried;
    bool silent;   // the page beside the program is being loaded, and it has not said a word
    DateTimeOffset last;

    /// <summary>One of the web view's processes failed. Like everything here, called on the window's own thread.</summary>
    public void Failed(CoreWebView2ProcessFailedKind kind)
    {
        if (kind is CoreWebView2ProcessFailedKind.BrowserProcessExited) post(() => end(new()));
        if (kind is not CoreWebView2ProcessFailedKind.RenderProcessExited) return;
        var now = time.GetUtcNow();
        if (now - last > Stood) tried = 0;
        last = now;
        silent = false;
        Await(new());
    }

    void Await(WindowLostException why)
    {
        Stop();
        ITimer? mine = null;
        mine = timer = time.CreateTimer(_ => post(() =>
        {
            if (!ReferenceEquals(mine, timer)) return;
            if (tried++ == Tries) { Stop(); end(why); return; }
            Await(why);   // before the load, which ends the wait when it begins
            load();
        }), null, Wait, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The page is being loaded, so somebody has taken care of it.</summary>
    public void Loading(bool packaged)
    {
        silent = packaged;
        Stop();
    }

    /// <summary>The page has been loaded. One that works has spoken by now or is about to.</summary>
    public void Loaded()
    {
        if (silent) Await(new(new("views.pageSilent")));
    }

    /// <summary>The page works. From here on it also draws what agents wrote, which may ask for files that never were.</summary>
    public void Spoke()
    {
        if (!silent) return;
        silent = false;
        Stop();
    }

    /// <summary>The page asked for a file that did not come along with the program.</summary>
    public void Missing(string file)
    {
        if (!silent) return;
        silent = false;
        post(() => end(WindowLostException.Without(file)));
    }

    void Stop()
    {
        timer?.Dispose();
        timer = null;
    }

    public void Dispose() => Stop();
}
