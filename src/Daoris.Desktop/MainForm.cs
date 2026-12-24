using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Shenora.Core.Shell;
using Shenora.Windows;
using Microsoft.Web.WebView2.Core;
using WebView2Control = Microsoft.Web.WebView2.WinForms.WebView2;

namespace Daoris.Desktop;

/// <summary>The window: a web view on the page, joined to the app's IPC dispatcher and event bus by Shenora's bridge.
/// The view is pinned to the page's own origin: a navigation
/// away is cancelled. A preview frame can show an inline document. Web and mail links open in the system's own programs.
/// A page that failed is loaded again. One that cannot be ends the app: the Host never runs behind a dead window (<see cref="PageLife"/>).
/// The frame is Shenora's frameless chrome: the page's title strip is the caption (it drags, maximizes and opens the system menu through Shenora's window commands),
/// and the window paints the caption buttons itself in the room the strip reserves, so the maximize button is the system's and offers Snap Layouts.</summary>
sealed class MainForm : OptimizedForm
{
    readonly WebView2Control view = new() { Dock = DockStyle.Fill };
    readonly WebViewIpcBridge bridge;
    readonly WebViewHost host;
    readonly WebViewHostOptions options;
    readonly TrayDesk desk;
    readonly Reminder reminder;
    readonly PageLife life;
    bool placed;   // the page has said where its caption room is; the window's own estimate stops

    /// <summary>The window ended because its page could not be brought back, which the person is told once everything has stopped.</summary>
    internal bool Lost { get; private set; }

    /// <summary>Interim copy of the page and line tokens until Shenora carries both colours in its theme call.</summary>
    static (Color Ground, Color Edge) Palette(bool dark) => dark ? (Color.FromArgb(0x11, 0x13, 0x16), Color.FromArgb(0x38, 0x3b, 0x42)) : (Color.FromArgb(0xf6, 0xf7, 0xf8), Color.FromArgb(0xd1, 0xd3, 0xd8));

    /// <summary>Whether the system's apps are dark, for the first paint; the page says its own theme as soon as it is drawn.</summary>
    static bool SystemDark() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    public MainForm(WebViewHostOptions options, IMessageDispatcher dispatcher, IEventBus events, ViewsModule views)
        : base(new OptimizedFormOptions { FramelessChrome = true, NativeCaptionButtons = true, BackColor = Palette(SystemDark()).Ground, DwmBorderColor = Palette(SystemDark()).Edge, ImmersiveDarkMode = SystemDark() })
    {
        this.options = options;
        Text = "Daoris";
        WndProcHook = KeepKeyboard;
        Width = 1180;
        Height = 780;
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(view);
        // Mapped here, late, because the commands need the live form. Maximize is the system's (Shenora's default for its frameless form).
        dispatcher.MapModule(new WindowCommandModule(new WindowCommandOptions
        {
            Window = this,
            CoordinateSpace = view,
            SetCaptionButtons = rects => { placed = true; SetCaptionButtons(rects); },
            ApplyTheme = dark => { var (ground, edge) = Palette(dark); ApplyChromeTheme(ground, edge, dark); },
        }));
        // The bridge is made before the web view starts, so no event is lost while it does.
        bridge = new WebViewIpcBridge(view, new WebViewIpcBridgeOptions
        {
            Dispatcher = dispatcher,
            EventBus = events,
            Shell = new ShellInfo { Name = "winforms", Capabilities = [ShellCapability.WindowChrome] },
        });
        host = new WebViewHost(view, options);
        desk = new TrayDesk(this);
        reminder = new Reminder(desk, views.Visit, TimeProvider.System);
        life = new PageLife(act => { if (IsHandleCreated && !IsDisposed) BeginInvoke(act); }, Reload, () => { Lost = true; Close(); }, TimeProvider.System);
        desk.Pressed += reminder.Open;
        Activated += (_, _) => reminder.Seen();
        views.Called = reminder.Take;
        Resize += (_, _) => Estimate();
        Load += async (_, _) => { Estimate(); await StartAsync(views); };
    }

    /// <summary>Interim, remove once Shenora's `OptimizedForm` handles it: a lone Alt (or F10) reaches the frameless window as `SC_KEYMENU` and would put the
    /// keyboard into the system menu, which the strip does not draw, so every key goes to it until two Escs. Answered here with nothing, as Chromium's frame does;
    /// Alt+Space (a nonzero `lParam`) still opens the menu.</summary>
    static IntPtr? KeepKeyboard(Message m) => m.Msg == 0x0112 && (m.WParam.ToInt64() & 0xFFF0) == 0xF100 && m.LParam == IntPtr.Zero ? IntPtr.Zero : null;

    /// <summary>Interim copy of --size-caption and --size-strip until Shenora supplies initial caption bounds.
    /// Keep the buttons usable even if the page never reports its caption room.</summary>
    void Estimate()
    {
        if (placed || !IsHandleCreated || IsDisposed) return;
        var scale = DpiHelper.ScaleFromDeviceDpi(DeviceDpi);
        int width = (int)Math.Round(46 * scale), height = (int)Math.Round(40 * scale), right = ClientSize.Width;
        if (right <= 3 * width) return;
        SetCaptionButtons(
        [
            new CaptionButtonRegion(CaptionButtonKind.Minimize, new Rectangle(right - 3 * width, 0, width, height)),
            new CaptionButtonRegion(CaptionButtonKind.Maximize, new Rectangle(right - 2 * width, 0, width, height)),
            new CaptionButtonRegion(CaptionButtonKind.Close, new Rectangle(right - width, 0, width, height)),
        ]);
    }

    async Task StartAsync(ViewsModule views)
    {
        try
        {
            await host.InitializeAsync();
            if (IsDisposed) return;
            Pin(view.CoreWebView2, Origin(host.IsDevelopment ? options.DevUrl! : "https://" + options.VirtualHost + "/"));
            bridge.Attach();   // after the core exists, before the page is navigated to
            host.Navigate();
        }
        catch (Exception e)
        {
            if (IsDisposed) return;
            MessageBox.Show(e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        // The native caller observes the host result once, after shutdown.
        // Here we only end the message loop when its service stops.
        await views.Running.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!IsDisposed) Close();
    }

    // A browser that has gone meanwhile says so by itself, which ends the window.
    void Reload()
    {
        try { view.CoreWebView2?.Reload(); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    static string Origin(string url) => new Uri(url).GetLeftPart(UriPartial.Authority);

    static bool IsOwn(string origin, string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.GetLeftPart(UriPartial.Authority) == origin;

    /// <summary>What a link the person pressed opens outside the window: a page in their browser, an address in their mail program. Nothing else is started from here.</summary>
    internal static string? Outside(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var link) && link.Scheme is ("http" or "https" or "mailto") ? link.AbsoluteUri : null;

    void Pin(CoreWebView2 core, string origin)
    {
        core.NavigationStarting += (_, e) =>
        {
            e.Cancel |= !IsOwn(origin, e.Uri);
            if (!e.Cancel) life.Loading();
        };
        core.FrameNavigationStarting += (_, e) => e.Cancel |= e.Uri != "about:srcdoc" && !IsOwn(origin, e.Uri);
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (!e.IsUserInitiated || Outside(e.Uri) is not { } link) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception error) { MessageBox.Show(this, error.Message, Text); }
        };
        core.ProcessFailed += (_, e) => life.Failed(e.ProcessFailedKind);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            life.Dispose();
            reminder.Dispose();
            desk.Dispose();
            bridge.Dispose();
        }
        base.Dispose(disposing);
    }
}
