using System.Text.Json;
using Daoris.Host;
using Daoris.Runtime;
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
    readonly Lock gate = new();
    HostWindow? current;
    WindowStatus status = new(0, 0, false, [], null);

    public ViewsModule(IMessageDispatcher dispatcher, IEventBus events, IFileDialogs? dialogs = null)
    {
        this.events = events;
        async Task<string?> Pick()
        {
            var result = await (dialogs ?? new Shenora.Windows.FileDialogs()).OpenFolderAsync(new()).ConfigureAwait(false);
            return result.Success && result.FilePath is { } path ? new Hal.Windows.WindowsPaths().FromSystem(path).Text : null;
        }
        dispatcher.MapModule(Name, routes =>
        {
            routes.Route("OPEN", request => Wire(Open(Read<OpenRequest>(request))));
            routes.RouteAsync("PRESS", async (request, cancel) =>
            {
                HostWindow? window;
                lock (gate) window = current;
                if (window is null) return Wire(PressReply.Denied("views.replaying", retryable: true));
                return Wire(await window.PressAsync(Read<PressRequest>(request), Pick).WaitAsync(cancel).ConfigureAwait(false));
            });
            routes.RouteAsync("CONTEXT", async (request, cancel) =>
            {
                HostWindow? window;
                lock (gate) window = current;
                if (window is null) return Wire(new ContextReply([], [], 0, null, new(new("views.replaying"))));
                return Wire(await window.ContextAsync(Read<ContextRequest>(request)).WaitAsync(cancel).ConfigureAwait(false));
            });
        });
    }

    static T Read<T>(IpcRequest request) =>
        request.Payload is JsonElement data && data.Deserialize<T>(Messages.Json) is { } message
            ? message : throw new JsonException("Missing Views payload.");
    static JsonElement Wire<T>(T message) => JsonSerializer.SerializeToElement(message, Messages.Json);

    OpenReply Open(OpenRequest request)
    {
        lock (gate)
        {
            if (current is null) return new(status, null, new(new("views.replaying")));
            var (snapshot, refusal) = current.Open(request);
            return new(status, snapshot, refusal);
        }
    }

    public Task Running { get; private set; } = Task.CompletedTask;
    public void Start(HostRuntime host, CancellationToken quit) => Running = Task.Run(() => RunAsync(host, quit));

    internal async Task RunAsync(HostRuntime host, CancellationToken quit)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(quit);
        Task listener = Task.CompletedTask;

        // A replacement must not inherit a single buffered change, even if the
        // previous listener was in the middle of a paint during the drain.
        async Task Listen(HostWindow window, Task previous)
        {
            try
            {
                await previous.ConfigureAwait(false);
                await Follow(window).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (window.Closing.IsCancellationRequested) { }
            catch { stop.Cancel(); throw; }
        }

        var lifetime = host.RunAsync(window => listener = Listen(window, listener), failure => Report(failure, quit), stop.Token);
        await DrainAsync(lifetime, () => listener).ConfigureAwait(false);
    }

    internal static async Task DrainAsync(Task host, Func<Task> lastListener)
    {
        // Only the host can install another listener. Join the final pair
        // together so a cancellation cannot outrank a fault on either side.
        await host.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Task.WhenAll(host, lastListener()).ConfigureAwait(false);
    }

    void Publish(WindowStatus next)
    {
        status = next with { Revision = status.Revision + 1 };
        events.Emit(Name, "STATUS", Wire(status));
    }

    internal void Report(RuntimeService.RestartRequired failure, CancellationToken quit)
    {
        if (quit.IsCancellationRequested) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        lock (gate)
        {
            // STATUS replaces the whole picture. Two losses can precede even
            // one page render. Keep the latest eight notices across streams.
            const int history = 7;
            RestartNotice[]? previous = status.Restart is { } prior
                ? [.. (prior.Previous ?? []).TakeLast(history - 1), prior with { Previous = null }]
                : null;
            Publish(status with { Restart = new(status.Revision + 1, Describe(failure), previous), Asks = [], Ready = false });
        }
    }

    internal static string Describe(Exception failure)
    {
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
        return failure is RuntimeService.RestartRequired { InnerException: { } cause }
            ? $"{failure.Message} · {cause.Message}" : failure.Message;
    }

    internal void Send(WindowChange change) => events.Emit(Name, "CHANGE", Wire(change));

    Task Follow(HostWindow window)
    {
        long stream;
        lock (gate)
        {
            current = window;
            stream = status.Stream + 1;
            Publish(status with { Stream = stream, Ready = false, Asks = [], Receipts = null });
        }

        void Ready()
        {
            lock (gate)
                if (!window.Closing.IsCancellationRequested) Publish(status with { Ready = true });
        }

        void Replace(Permission[] cards, PermissionReceipt[] receipts)
        {
            lock (gate)
                if (!window.Closing.IsCancellationRequested) Publish(status with { Asks = cards, Receipts = receipts });
        }

        void Paint(ChangeMsg change)
        {
            if (!window.Closing.IsCancellationRequested)
                Send(new(stream, change));
        }

        return new WindowFeed(window, Ready, Replace, Paint).ListenAsync();
    }
}
