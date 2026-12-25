using Daoris.Host;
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

    /// <summary>What ended the window before the person did. They are told once everything has stopped, so no dialog stands before work that still runs.</summary>
    internal Exception? Failure { get; private set; }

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
        life = new PageLife(act => { if (IsHandleCreated && !IsDisposed) BeginInvoke(act); }, Reload, End, TimeProvider.System);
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
            Pin(view.CoreWebView2, Origin(host.IsDevelopment ? options.DevUrl! : Packaged));
            bridge.Attach();   // after the core exists, before the page is navigated to
            host.Navigate();
        }
        catch (Exception e)
        {
            End(Unopened(e));
            return;
        }
        // The native caller observes the host result once, after shutdown.
        // Here we only end the message loop when its service stops.
        await views.Running.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!IsDisposed) Close();
    }

    void End(Exception why)
    {
        // The person who closes the window while it starts has caused what fails then.
        if (IsDisposed || Disposing) return;
        Failure ??= why;
        Close();
    }

    /// <summary>Why the window did not open, with what to do about it. Anything else keeps its own words.</summary>
    Exception Unopened(Exception failure) => failure switch
    {
        // The second is a runtime that is there and damaged. The variable goes before what the computer has, so installing one would not help.
        WebView2RuntimeNotFoundException or { HResult: unchecked((int)0x800700C1) } =>
            Environment.GetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER") is { Length: > 0 } folder
                ? new WindowLostException(new("views.webViewFolder", new Dictionary<string, string> { ["folder"] = folder }), failure)
                : new WindowLostException(new("views.webViewMissing"), failure),
        TimeoutException => new WindowLostException(new("views.webViewSlow"), failure),
        InvalidOperationException when !options.ResourceProvider!.Exists("index.html") => WindowLostException.Without("page/index.html"),
        _ => failure,
    };

    // A browser that has gone meanwhile says so by itself, which ends the window.
    void Reload()
    {
        try { view.CoreWebView2?.Reload(); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    string Packaged => "https://" + options.VirtualHost + "/";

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
            if (!e.Cancel) life.Loading(packaged: IsOwn(Origin(Packaged), e.Uri));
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
        core.WebMessageReceived += (_, _) => life.Spoke();
        core.NavigationCompleted += (_, e) =>
        {
            // A status means that a server answered. What it says of its own page stays in view.
            if (e.IsSuccess || e.HttpStatusCode != 0 || origin == Origin(Packaged) || e.WebErrorStatus is CoreWebView2WebErrorStatus.OperationCanceled or CoreWebView2WebErrorStatus.ConnectionAborted)
            {
                life.Loaded();
                return;
            }
            // Development with no page server running, as on a computer whose owner develops something else. The page beside the program serves.
            origin = Origin(Packaged);
            core.Navigate(Packaged + "index.html");
        };
        // Shenora, asked first, has answered from the files beside the program.
        core.WebResourceRequested += (_, e) =>
        {
            if (e.Response is { StatusCode: 404 } && e.ResourceContext is CoreWebView2WebResourceContext.Document
                or CoreWebView2WebResourceContext.Script or CoreWebView2WebResourceContext.Stylesheet) life.Missing("page" + new Uri(e.Request.Uri).AbsolutePath);
        };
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
