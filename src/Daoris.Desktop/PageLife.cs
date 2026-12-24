using Microsoft.Web.WebView2.Core;

namespace Daoris.Desktop;

/// <summary>What the failure of one of the web view's processes means for the window. Chromium starts its helpers again by itself, a frame takes only itself along,
/// and a page that stopped answering while the machine was busy is alive. None of them ends anything. A page whose renderer is gone is loaded again at once by
/// Shenora, but not twice within a few seconds, which is just when a machine short of memory takes it away again. It is then asked for here, a while later. Ending
/// the window stops every agent at work, so that is left for when the page does not come back at all or the browser itself is gone: the Host never runs on behind
/// a window that nothing will be drawn in.</summary>
sealed class PageLife(Action<Action> post, Action load, Action end, TimeProvider time) : IDisposable
{
    /// <summary>How long a page without a renderer waits for somebody to load it before it is asked for here. Longer than Shenora's own pause between two loads.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    /// <summary>A page that failed this long after the last time had come back in between.</summary>
    internal static readonly TimeSpan Stood = TimeSpan.FromMinutes(1);
    /// <summary>How often it is asked for here before it counts as lost.</summary>
    internal const int Tries = 3;

    ITimer? timer;
    int tried;
    DateTimeOffset last;

    /// <summary>One of the web view's processes failed. Like everything here, called on the window's own thread.</summary>
    public void Failed(CoreWebView2ProcessFailedKind kind)
    {
        if (kind is CoreWebView2ProcessFailedKind.BrowserProcessExited) post(end);
        if (kind is not CoreWebView2ProcessFailedKind.RenderProcessExited) return;
        var now = time.GetUtcNow();
        if (now - last > Stood) tried = 0;
        last = now;
        Await();
    }

    void Await()
    {
        Loading();
        ITimer? mine = null;
        mine = timer = time.CreateTimer(_ => post(() =>
        {
            if (!ReferenceEquals(mine, timer)) return;
            if (tried++ == Tries) { Loading(); end(); return; }
            Await();   // before the load, which ends the wait when it begins
            load();
        }), null, Wait, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The page is being loaded, so somebody has taken care of it.</summary>
    public void Loading()
    {
        timer?.Dispose();
        timer = null;
    }

    public void Dispose() => Loading();
}
