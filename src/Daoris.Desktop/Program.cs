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
        try
        {
            var home = Home.Resolve();
            var lease = TimeSpan.FromSeconds(30);
            Run(home, HostRuntime.Windows(home, [], new(4, TimeSpan.FromSeconds(5)),
                new(lease, lease, lease), TimeSpan.FromMilliseconds(100)), args);
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(ViewsModule.Describe(e), "Daoris", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    internal static void Run(Home home, HostRuntime host, string[] args)
    {
        var builder = ShenoraApplication.CreateBuilder(new ShenoraApplicationOptions
        {
            Args = args, ApplicationName = "Daoris", Paths = new() { DataDirectory = home.Folder },
        });
        using var quit = new CancellationTokenSource();
        ExceptionDispatchInfo? failure = null;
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
                UserDataFolder = home.WebViewData,
                IsDevelopment = sp.GetRequiredService<ShenoraEnvironment>().IsDevelopment,
            },
            Pipeline = sp.GetRequiredService<WebViewPipeline>(),
            DevUrl = "http://localhost:3920",
            VirtualHost = "daoris.page",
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
            MainForm = sp => sp.GetRequiredService<MainForm>(),
            WindowState = new WindowStateHostOptions { Store = _ => new JsonFileWindowStateStore(home.WindowState) },
        });
        using var app = builder.Build();
        app.Run();
        failure?.Throw();
    }
}
