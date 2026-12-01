using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Daoris.Shell;

/// <summary>The window: a web view drawing the page from its folder, mapped as `https://daoris.page/`. Each line the host writes to this process's
/// standard input is posted to the page, and each message the page posts is written to standard output as one line; the shell itself handles only
/// `title`, `focus` and `close`. No developer tools, no menu, navigation pinned to the page's folder, new windows denied.</summary>
sealed class ShellForm : Form
{
    const string Origin = "https://daoris.page/";
    readonly WebView2 view = new() { Dock = DockStyle.Fill };
    readonly string data, page;
    readonly StreamWriter toHost = new(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

    public ShellForm(string data, string page)
    {
        this.data = data;
        this.page = page;
        Text = "Daoris";
        Width = 1180;
        Height = 780;
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(view);
        Load += async (_, _) => await StartAsync();
    }

    async Task StartAsync()
    {
        await view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, data));
        var web = view.CoreWebView2;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.AreDefaultContextMenusEnabled = false;
        web.Settings.AreBrowserAcceleratorKeysEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        web.SetVirtualHostNameToFolderMapping("daoris.page", page, CoreWebView2HostResourceAccessKind.Deny);
        web.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin, StringComparison.Ordinal);
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.WebMessageReceived += (_, e) => toHost.WriteLine(e.WebMessageAsJson);
        web.Navigate(Origin + "index.html");
        _ = Task.Run(ReadHostAsync);
    }

    /// <summary>The host's lines to the page; its end of the pipe closing closes the window.</summary>
    async Task ReadHostAsync()
    {
        var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        while (await reader.ReadLineAsync() is { } line) BeginInvoke(() => Receive(line));
        BeginInvoke(Close);
    }

    void Receive(string line)
    {
        switch ((string?)JsonNode.Parse(line)?["type"])
        {
            case "title": Text = (string?)JsonNode.Parse(line)!["text"] ?? Text; break;
            case "focus": Activate(); break;
            case "close": Close(); break;
            default: view.CoreWebView2.PostWebMessageAsJson(line); break;
        }
    }
}
