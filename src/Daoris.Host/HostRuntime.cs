using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Runtime;
using OpenRequest = Daoris.Views.OpenRequest;

namespace Daoris.Host;

/// <summary>The desktop's services over one home. The same clock times the kernel, platform
/// service, configuration, permission cards and runtime.</summary>
public sealed class HostRuntime(Home home, IFiles files, IProcesses programs, IReadOnlyList<IDriver> drivers,
    Policy policy, TakeLeases leases, TimeProvider clock, TimeSpan retry)
{
    internal Func<string, IStore> OpenStore { get; init; } = path => new SqliteStore(path);

    public static HostRuntime Windows(Home home, IReadOnlyList<IDriver> drivers, Policy policy, TakeLeases leases, TimeSpan retry) =>
        new(home, new SystemFiles(), new SystemProcesses(), drivers, policy, leases, TimeProvider.System, retry);

    /// <summary>Publish a fresh stream for each replay. A restart is reported with its
    /// original cause. A failed open or failed drain ends the host instead of racing a retry.</summary>
    public async Task RunAsync(Action<HostWindow> opened, Action<RuntimeService.RestartRequired> report, CancellationToken quit)
    {
        using var held = home.TakeLock();
        var picker = new FolderPicker();
        OpenRequest? place = new("home");
        while (place is not null && !quit.IsCancellationRequested)
            place = await RunOnceAsync(place, picker, opened, report, quit).ConfigureAwait(false);
    }

    async Task<OpenRequest?> RunOnceAsync(OpenRequest place, FolderPicker picker, Action<HostWindow> opened,
        Action<RuntimeService.RestartRequired> report, CancellationToken quit)
    {
        using var store = OpenStore(Path.Combine(home.Folder, "record.db"));
        await using var kernel = Microkernel.Open(store, clock, Services.Charter, retry, leases.Direct);
        var hal = kernel.Attach(kernel.Members[0]);
        var config = kernel.Attach(kernel.Members[1]);
        var runtime = kernel.Attach(kernel.Members[2]);
        var window = kernel.Attach(kernel.Members[3]);
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(quit);
        using var stop = new CancellationTokenSource();
        List<Task> readers = [];
        var running = Task.CompletedTask;
        HostWindow? stream = null;
        OpenRequest? reopen = null;

        async Task RuntimeClosed()
        {
            stop.Cancel();
            try { await running.ConfigureAwait(false); }
            catch (RuntimeService.RestartRequired failure)
            {
                // Quit can win WhenAny while the runtime is still leaving its group.
                stream!.Restarting = true;
                report(failure);
                reopen = stream.Place;
            }
        }

        try
        {
            var platform = await HalService.OpenAsync(hal, files, programs, policy.Resident, leases.Runtime, clock).ConfigureAwait(false);
            var serving = platform.RunAsync();
            readers.Add(serving);
            var configuration = await ConfigurationService.OpenAsync(config, home.Path.Text, leases.Queue, clock).ConfigureAwait(false);
            var configuring = configuration.RunAsync();
            readers.Add(configuring);
            stream = await HostWindow.JoinAsync(window, leases.Runtime, clock, store, place, closing.Token, picker).ConfigureAwait(false);
            var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            readers.Add(stream.ReadAsync(recovered.Task));
            var sessions = await RuntimeService.OpenAsync(runtime, home.Path.Text, kernel.Attach, drivers, policy, leases, clock).ConfigureAwait(false);
            running = sessions.RunAsync(stop.Token);
            recovered.SetResult();
            var ended = Task.WhenAny([running, .. readers]);
            if (!ended.IsCompleted && !quit.IsCancellationRequested) opened(stream);
            var finished = await ended.WaitAsync(quit).ConfigureAwait(false);
            if (finished.IsCompletedSuccessfully && !quit.IsCancellationRequested)
            {
                var name = finished == serving ? Services.Hal : finished == configuring ? Services.Config
                    : finished == running ? Services.Runtime : Services.Window;
                throw new InvalidOperationException($"{name} stopped before quit");
            }
            // Closing callbacks can press the old window before the drain reports the loss.
            stream.Restarting = running.Exception?.InnerException is RuntimeService.RestartRequired;
        }
        catch (OperationCanceledException) when (quit.IsCancellationRequested) { }
        finally
        {
            try
            {
                try { closing.Cancel(); }
                finally
                {
                    if (stream is null) await window.DisposeAsync().ConfigureAwait(false);
                    else await stream.CloseAsync(RuntimeClosed()).ConfigureAwait(false);
                }
            }
            finally
            {
                // Hal reports exits through runtime shutdown and drains the programs here.
                // Runtime and started work stay attached until kernel disposal, before store disposal.
                await config.DisposeAsync().ConfigureAwait(false);
                await hal.DisposeAsync().ConfigureAwait(false);
                await Task.WhenAll(readers).ConfigureAwait(false);
            }
        }
        return reopen;
    }
}
