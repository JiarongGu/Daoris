using Daoris.Views;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Shenora.Core.Shell;
using Shenora.Windows;
using Microsoft.Web.WebView2.Core;
using WebView2Control = Microsoft.Web.WebView2.WinForms.WebView2;

namespace Daoris.Desktop;

/// <summary>The window: a web view on the page, joined to the app's IPC dispatcher and event bus by Shenora's bridge. The page's calls reach Views' module
/// through the bridge and nothing else reaches it, which is why a press through it is root's. The view is pinned to the page's own origin: a navigation
/// or a frame that leaves it is cancelled and a new window is denied, so no other page holds the bridge. A failed renderer ends the app: the Host never runs behind
/// a dead window.
/// The frame is Shenora's frameless chrome: the page's title strip is the caption (it drags, maximizes and opens the system menu through Shenora's window commands),
/// and the window paints the caption buttons itself in the room the strip reserves, so the maximize button is the system's and offers Snap Layouts.</summary>
sealed class MainForm : OptimizedForm
{
    readonly WebView2Control view = new() { Dock = DockStyle.Fill };
    readonly WebViewIpcBridge bridge;
    readonly WebViewHost host;
    readonly ViewService views;
    readonly WebViewHostOptions options;
    bool placed;   // the page has said where its caption room is; the window's own estimate stops

    /// <summary>The page's grounds and edges (`tokens.css`: `page` and `line`, light and dark), which the frame wears before the page is drawn and while it
    /// resizes. Interim: Shenora is to carry the colours in its theme call, after which this copy goes.</summary>
    static (Color Ground, Color Edge) Palette(bool dark) => dark ? (Color.FromArgb(0x11, 0x13, 0x16), Color.FromArgb(0x38, 0x3b, 0x42)) : (Color.FromArgb(0xf6, 0xf7, 0xf8), Color.FromArgb(0xd1, 0xd3, 0xd8));

    /// <summary>Whether the system's apps are dark, for the first paint; the page says its own theme as soon as it is drawn.</summary>
    static bool SystemDark() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    public MainForm(WebViewHostOptions options, IMessageDispatcher dispatcher, IEventBus events, OwnerSurface surface)
        : base(new OptimizedFormOptions { FramelessChrome = true, NativeCaptionButtons = true, BackColor = Palette(SystemDark()).Ground, DwmBorderColor = Palette(SystemDark()).Edge, ImmersiveDarkMode = SystemDark() })
    {
        this.options = options;
        views = surface.Views;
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
            // The frame the page draws, and the one dialog it uses: choosing a repository's folder.
            Shell = new ShellInfo { Name = "winforms", Capabilities = [ShellCapability.WindowChrome, ShellCapability.FolderPicker] },
        });
        host = new WebViewHost(view, options);
        Resize += (_, _) => Estimate();
        Load += async (_, _) => { Estimate(); await StartAsync(); };
    }

    /// <summary>Whether the window is in front is the desktop's to know: Views is told when the window is activated or deactivated, and judges
    /// from it whether a wait is noticed outside the window.</summary>
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); views.Front(WindowState != FormWindowState.Minimized); }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); views.Front(false); }

    /// <summary>Interim, remove once Shenora's `OptimizedForm` handles it: a lone Alt (or F10) reaches the frameless window as `SC_KEYMENU` and would put the
    /// keyboard into the system menu, which the strip does not draw, so every key goes to it until two Escs. Answered here with nothing, as Chromium's frame does;
    /// Alt+Space (a nonzero `lParam`) still opens the menu.</summary>
    static IntPtr? KeepKeyboard(Message m) => m.Msg == 0x0112 && (m.WParam.ToInt64() & 0xFFF0) == 0xF100 && m.LParam == IntPtr.Zero ? IntPtr.Zero : null;

    /// <summary>Until the page reports its caption room (a default from the system's metrics comes with Shenora, after which this estimate goes), the window holds the buttons where the strip puts them (three of 46 by 40 CSS px at the top right,
    /// `--size-caption` and `--size-strip`), so a window whose page is slow or never comes can still be minimized and closed.</summary>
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

    async Task StartAsync()
    {
        try
        {
            await host.InitializeAsync();
            Pin(view.CoreWebView2, Origin(host.IsDevelopment ? options.DevUrl! : "https://" + options.VirtualHost + "/"));
            bridge.Attach();   // after the core exists, before the page is navigated to
            host.Navigate();
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    static string Origin(string url) => new Uri(url).GetLeftPart(UriPartial.Authority);

    static bool IsOwn(string origin, string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.GetLeftPart(UriPartial.Authority) == origin;

    void Pin(CoreWebView2 core, string origin)
    {
        core.NavigationStarting += (_, e) => e.Cancel |= !IsOwn(origin, e.Uri);
        core.FrameNavigationStarting += (_, e) => e.Cancel |= !IsOwn(origin, e.Uri);
        core.NewWindowRequested += (_, e) => e.Handled = true;   // handled and not opened: denied
        core.ProcessFailed += (_, _) => BeginInvoke(Close);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) bridge.Dispose();
        base.Dispose(disposing);
    }
}
