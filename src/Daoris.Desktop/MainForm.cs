using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Shenora.Core.Shell;
using Shenora.Windows;
using Microsoft.Web.WebView2.Core;
using WebView2Control = Microsoft.Web.WebView2.WinForms.WebView2;

namespace Daoris.Desktop;

/// <summary>The window: a web view on the page, joined to the app's IPC dispatcher and event bus by Shenora's bridge. The page's calls reach Views' module
/// through the bridge and nothing else reaches it, which is why a press through it is the owner's. The view is pinned to the page's own origin: a navigation
/// or a frame that leaves it is cancelled and a new window is denied, so no other page holds the bridge. A failed renderer ends the app: the Host never runs behind
/// a dead window.</summary>
sealed class MainForm : Form
{
    readonly WebView2Control view = new() { Dock = DockStyle.Fill };
    readonly WebViewIpcBridge bridge;
    readonly WebViewHost host;
    readonly WebViewHostOptions options;

    public MainForm(WebViewHostOptions options, IMessageDispatcher dispatcher, IEventBus events)
    {
        this.options = options;
        Text = "Daoris";
        Width = 1180;
        Height = 780;
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(view);
        // The bridge is made before the web view starts, so no event is lost while it does.
        bridge = new WebViewIpcBridge(view, new WebViewIpcBridgeOptions
        {
            Dispatcher = dispatcher,
            EventBus = events,
            Shell = new ShellInfo { Name = "winforms", Capabilities = [ShellCapability.FolderPicker] },   // the one dialog the page uses: choosing a repository's folder
        });
        host = new WebViewHost(view, options);
        Load += async (_, _) => await StartAsync();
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
