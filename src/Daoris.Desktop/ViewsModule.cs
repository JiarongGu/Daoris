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
    /// <summary>What the page calls the person for, or nothing once that is settled. The window hears it. Without one nobody is reminded.</summary>
    internal Action<Call?>? Called { get; set; }

    public ViewsModule(IMessageDispatcher dispatcher, IEventBus events, IFileDialogs? dialogs = null)
    {
        this.events = events;
        Feed = new(status => events.Emit(Name, "STATUS", Wire(status)), Send);
        async Task<string?> Pick()
        {
            var result = await (dialogs ?? new Shenora.Windows.FileDialogs()).OpenFolderAsync(new()).ConfigureAwait(false);
            return result.Success && result.FilePath is { } path && Feed.Current is { } window ? window.Paths.FromSystem(path).Text : null;
        }
        // Enter the feed in arrival order, off the window thread. Only the start of a press is ordered:
        // waiting for its reply (a folder picker, for example) must not hold up the next request.
        var ordered = new TaskFactory(CancellationToken.None, TaskCreationOptions.HideScheduler | TaskCreationOptions.DenyChildAttach,
            TaskContinuationOptions.None, new ConcurrentExclusiveSchedulerPair().ExclusiveScheduler);
        dispatcher.MapModule(Name, routes =>
        {
            routes.RouteAsync("OPEN", async (request, cancel) =>
                await ordered.StartNew(() => Wire(Feed.Open(Read<OpenRequest>(request))), cancel).ConfigureAwait(false));
            routes.Route("CALL", request =>
            {
                Called?.Invoke(request.Payload is JsonElement { ValueKind: JsonValueKind.Object } ? Read<Call>(request) : null);
                return null;
            });
            routes.RouteAsync("PRESS", async (request, cancel) =>
                Wire(await ordered.StartNew(() => Feed.PressAsync(Read<PressRequest>(request), Pick)).Unwrap().WaitAsync(cancel).ConfigureAwait(false)));
            routes.RouteAsync("CONTEXT", async (request, cancel) =>
                Wire(await ordered.StartNew(() => Feed.ContextAsync(Read<ContextRequest>(request)), cancel).Unwrap().WaitAsync(cancel).ConfigureAwait(false)));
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
    /// <summary>Leads the page to a place, as a press on it would.</summary>
    internal void Visit(string place) => events.Emit(Name, "VISIT", Wire(new { place }));
}
