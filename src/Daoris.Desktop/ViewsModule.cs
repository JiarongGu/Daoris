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
            return result.Success && result.FilePath is { } path ? Drivers.Installed.Platform.Paths.FromSystem(path).Text : null;
        }
        dispatcher.MapModule(Name, routes =>
        {
            routes.Route("OPEN", request => Wire(Feed.Open(Read<OpenRequest>(request))));
            routes.RouteAsync("PRESS", async (request, cancel) =>
                Wire(await Feed.PressAsync(Read<PressRequest>(request), Pick).WaitAsync(cancel).ConfigureAwait(false)));
            routes.RouteAsync("CONTEXT", async (request, cancel) =>
                Wire(await Feed.ContextAsync(Read<ContextRequest>(request)).WaitAsync(cancel).ConfigureAwait(false)));
        });
    }

    static T Read<T>(IpcRequest request) =>
        request.Payload is JsonElement data && data.Deserialize<T>(Messages.Json) is { } message
            ? message : throw new JsonException("Missing Views payload.");
    static JsonElement Wire<T>(T message) => JsonSerializer.SerializeToElement(message, Messages.Json);

    public Task Running { get; private set; } = Task.CompletedTask;
    public void Start(HostRuntime host, CancellationToken quit) => Running = Task.Run(() => Feed.RunAsync(host, Daoris.Configuration.PressSeat.Desktop, quit));

    internal static string Describe(Exception failure) => new Catalogue().Describe(failure);

    internal void Send(WindowChange change) => events.Emit(Name, "CHANGE", Wire(change));
}
