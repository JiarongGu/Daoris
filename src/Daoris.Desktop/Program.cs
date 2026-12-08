using Daoris.Desktop;
using Daoris.Host;
using Daoris.Views;
using Microsoft.Extensions.DependencyInjection;
using Shenora;
using Shenora.Core.Ipc;
using Shenora.Modules.FileDialog;
using Shenora.Core.Shell;
using Shenora.Core.WebView;
using Shenora.Windows;

/// <summary>Root's desktop: a Shenora app that runs the host's composition in process and shows the page. `gen-types <src folder>` writes the page's
/// contract (the build runs it) and ends.</summary>
static class Program
{
    /// <summary>Root's *Open folder*: the folder in the machine's file manager. The host reads the path from its own records; no row or press names one.</summary>
    static void OpenFolder(string folder)
    {
        if (Directory.Exists(folder)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = folder, UseShellExecute = true })?.Dispose();
    }

    /// <summary>The address of an agent's own sign-in, which the agent gave and the host keeps (a press never names one): only https, in the machine's own browser.</summary>
    static void OpenLink(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = address.AbsoluteUri, UseShellExecute = true })?.Dispose();
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["gen-types", var src])
        {
            TypeGenerator.Write(src);
            return 0;
        }
        HostRuntime? host = null;   // started after Shenora's single-instance gate: a second launch never takes the home
        var builder = ShenoraApplication.CreateBuilder(new ShenoraApplicationOptions { Args = args, ApplicationName = "Daoris" });
        // Off the window's thread both ways: the runtime's tasks must not run their continuations on a thread that waits for them.
        builder.OnStarting(_ => host = Task.Run(() => HostRuntime.Start(openFolder: OpenFolder, openLink: OpenLink)).GetAwaiter().GetResult());
        builder.OnStopping(_ =>
        {
            host?.OwnerSurface.Views.MarkLeft();   // root's seen mark: what ends from here on is "finished since you left"
            if (host is not null) Task.Run(() => host.DisposeAsync().AsTask()).GetAwaiter().GetResult();
        });
        builder.Services.AddSingleton(_ => host!.OwnerSurface);
        builder.Services.AddIpcModule<ViewsModule>();
        builder.Services.AddIpcModule<FileDialogModule>();   // Shenora's dialogs: the page chooses a repository's folder through it
        // Development mode is Shenora's, from DOTNET_ENVIRONMENT or a `.dev` marker beside the app, and off in a release build: it turns the devtools and the debugging port
        // on (the window's captures are taken through it) and serves the page from its dev server.
        builder.Services.AddSingleton(sp => new WebViewEnvironmentOptions { UserDataFolder = sp.GetRequiredService<ShenoraPaths>().DataArea("webview2"), IsDevelopment = sp.GetRequiredService<ShenoraEnvironment>().IsDevelopment });
        builder.Services.AddSingleton(sp => new WebViewHostOptions
        {
            Environment = sp.GetRequiredService<WebViewEnvironmentOptions>(),
            Pipeline = sp.GetRequiredService<WebViewPipeline>(),
            DevUrl = "http://localhost:3920",   // the page's dev server (vite.config.ts), used only in development
            VirtualHost = "daoris.page",
            // The page the build laid beside the app (`page/`): a window shows nothing else.
            ResourceProvider = new EmbeddedResourceProvider(new EmbeddedResourceProviderOptions
            {
                Assembly = typeof(Program).Assembly,
                ResourcePrefix = "Daoris.Desktop.page",
                FileFallbackDirectory = Path.Combine(AppContext.BaseDirectory, "page"),
                PreferFiles = true,
            }),
        });
        builder.Services.AddSingleton<MainForm>();
        builder.UseWindows(new WindowsHostOptions
        {
            MainForm = sp => sp.GetRequiredService<MainForm>(),
            WindowState = new WindowStateHostOptions
            {
                Store = sp => new JsonFileWindowStateStore(Path.Combine(sp.GetRequiredService<ShenoraPaths>().DataArea("config"), "window-state.json")),
            },
        });
        try
        {
            using var app = builder.Build();
            app.Run();
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "Daoris", MessageBoxButtons.OK, MessageBoxIcon.Error);   // a home held by another host says who holds it
            return 1;
        }
    }
}
