using System.Text.Json;
using Daoris.Host;
using Daoris.Views;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Shenora.Modules.FileDialog;

namespace Daoris.Desktop;

/// <summary>One page, one subscription per host lifetime. The dispatcher and event
/// bus transport JSON elements, so Shenora never reinterprets a Views enum or null.</summary>
sealed class ViewsModule
{
    const string Name = "VIEWS";
    readonly IEventBus events;
    internal WindowFeed Feed { get; }

    public ViewsModule(IMessageDispatcher dispatcher, IEventBus events, IFileDialogs? dialogs = null)
    {
        this.events = events;
        Feed = new(status => events.Emit(Name, "STATUS", Wire(status)), Send);
        async Task<string?> Pick()
        {
            var result = await (dialogs ?? new Shenora.Windows.FileDialogs()).OpenFolderAsync(new()).ConfigureAwait(false);
            return result.Success && result.FilePath is { } path ? new Hal.Windows.WindowsPaths().FromSystem(path).Text : null;
        }
        dispatcher.MapModule(Name, routes =>
        {
            routes.Route("OPEN", request => Wire(Feed.Open(Read<OpenRequest>(request))));
            routes.RouteAsync("PRESS", async (request, cancel) =>
            {
                var window = Feed.Current;
                if (window is null) return Wire(PressReply.Denied("views.replaying", retryable: true));
                return Wire(await window.PressAsync(Read<PressRequest>(request), Pick).WaitAsync(cancel).ConfigureAwait(false));
            });
            routes.RouteAsync("CONTEXT", async (request, cancel) =>
            {
                var window = Feed.Current;
                if (window is null) return Wire(new ContextReply([], [], 0, null, new(new("views.replaying"))));
                return Wire(await window.ContextAsync(Read<ContextRequest>(request)).WaitAsync(cancel).ConfigureAwait(false));
            });
        });
    }

    static T Read<T>(IpcRequest request) =>
        request.Payload is JsonElement data && data.Deserialize<T>(Messages.Json) is { } message
            ? message : throw new JsonException("Missing Views payload.");
    static JsonElement Wire<T>(T message) => JsonSerializer.SerializeToElement(message, Messages.Json);

    public Task Running { get; private set; } = Task.CompletedTask;
    public void Start(HostRuntime host, CancellationToken quit) => Running = Task.Run(() => Feed.RunAsync(host, quit));

    internal static string Describe(Exception failure)
    {
        if (failure is Runtime.RuntimeService.RestartRequired restart) return WindowFeed.Describe(restart);
        if (failure is Kernel.EarlierBuildException)
        {
            // The host failed before the page could open. Use the same
            // catalogues and system language as its first render.
            var culture = System.Globalization.CultureInfo.CurrentUICulture;
            var language = culture.TwoLetterISOLanguageName == "zh" ? "zh-Hans" : "en";
            using var resource = typeof(ViewsModule).Assembly.GetManifestResourceStream($"catalogue.{language}.json");
            if (resource is null) return failure.Message;
            using var catalogue = JsonDocument.Parse(resource);
            return catalogue.RootElement.GetProperty("views.earlierHome").GetString() ?? failure.Message;
        }
        return failure.Message;
    }

    internal void Send(WindowChange change) => events.Emit(Name, "CHANGE", Wire(change));
}
