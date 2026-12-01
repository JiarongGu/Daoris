using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Shenora.Core.Shell;
using Shenora.Windows;
using WebView2Control = Microsoft.Web.WebView2.WinForms.WebView2;

namespace Daoris.Desktop;

/// <summary>The window: a web view on the page, joined to the app's IPC dispatcher and event bus by Shenora's bridge. The page's calls reach Views' module
/// through the bridge and nothing else reaches it, which is why a press through it is the owner's.</summary>
sealed class MainForm : Form
{
    readonly WebView2Control view = new() { Dock = DockStyle.Fill };
    readonly WebViewIpcBridge bridge;
    readonly WebViewHost host;

    public MainForm(WebViewHostOptions options, IMessageDispatcher dispatcher, IEventBus events)
    {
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
            Shell = new ShellInfo { Name = "winforms", Capabilities = [] },
        });
        host = new WebViewHost(view, options);
        Load += async (_, _) => await StartAsync();
    }

    async Task StartAsync()
    {
        try
        {
            await host.InitializeAsync();
            bridge.Attach();   // after the core exists, before the page is navigated to
            host.Navigate();
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) bridge.Dispose();
        base.Dispose(disposing);
    }
}
