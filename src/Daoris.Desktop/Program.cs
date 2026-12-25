using System.Runtime.ExceptionServices;
using Daoris.Host;
using Microsoft.Extensions.DependencyInjection;
using Shenora;
using Shenora.Core.Shell;
using Shenora.Core.WebView;
using Shenora.Windows;

namespace Daoris.Desktop;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (Drivers.Installed.Enter(args) is { } done) return done;
        try
        {
            var (home, into) = Home.OpeningAsync(Drivers.Installed.Platform).GetAwaiter().GetResult();
            if (into is not null)
            {
                // Before the window: it would keep its own files in a home that stays with the earlier build.
                if (!EarlierHome.Bring(Drivers.Installed.Start(home), home, into)) return 0;
                home = into;
            }
            Run(home, Drivers.Installed.Start(home), args);
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(ViewsModule.Describe(e), "Daoris", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    internal static void Run(Home home, HostRuntime host, string[] args, Action<MainForm>? created = null)
    {
        var builder = ShenoraApplication.CreateBuilder(new ShenoraApplicationOptions
        {
            Args = args, ApplicationName = "Daoris", Paths = new() { DataDirectory = home.Folder },
        });
        using var quit = new CancellationTokenSource();
        ExceptionDispatchInfo? failure = null;
        MainForm? window = null;
        builder.Services.AddSingleton<ViewsModule>();
        // Shenora has acquired the profile before starting the host. Never let a
        // service continuation depend on the UI thread that waits for its drain.
        builder.OnStarting(app => app.Services.GetRequiredService<ViewsModule>().Start(host, quit.Token));
        builder.OnStopping(app =>
        {
            // Shenora finishes stopping even when a callback throws. Carry the
            // original exception out of the message loop to the native dialog.
            try
            {
                quit.Cancel();
                app.Services.GetRequiredService<ViewsModule>().Running.WaitAsync(TimeSpan.FromMinutes(1)).GetAwaiter().GetResult();
            }
            catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
        });
        builder.Services.AddSingleton(sp => new WebViewHostOptions
        {
            Environment = new WebViewEnvironmentOptions
            {
                UserDataFolder = Path.Combine(home.Folder, "webview2"),
                IsDevelopment = sp.GetRequiredService<ShenoraEnvironment>().IsDevelopment,
            },
            Pipeline = sp.GetRequiredService<WebViewPipeline>(),
            DevUrl = "http://localhost:3920",
            VirtualHost = "daoris.page",
            // A renderer that is gone is replaced by loading the page again. Written here because `PageLife` ends the app where Shenora does not.
            ReloadOnRenderProcessFailure = true,
            // Let WebView2 save what the page itself made up: a plain-text result, or a file it read whole. Shenora cancels unhandled downloads.
            OnDownloadStarting = e => e.DownloadOperation.Uri is var address
                && (address.StartsWith("data:text/plain;charset=utf-8,", StringComparison.OrdinalIgnoreCase)
                    || address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)),
            // Shenora's name for it. The page lies beside the program and nothing is embedded, so the prefix matches nothing.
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
            SingleInstance = new SingleInstanceHostOptions { Scope = home.Instance },
            MainForm = sp =>
            {
                var form = window = sp.GetRequiredService<MainForm>();
                created?.Invoke(form);
                return form;
            },
            WindowState = new WindowStateHostOptions { Store = _ => new JsonFileWindowStateStore(Path.Combine(home.Folder, "window-state.json")) },
        });
        using var app = builder.Build();
        app.Run();
        failure?.Throw();
        if (window?.Failure is { } why) ExceptionDispatchInfo.Throw(why);
    }
}
