using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Driver.Claude;
using Daoris.Driver.Codex;
using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Plugins;
using Daoris.Records;
using Daoris.Runtime;
using Daoris.Views;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>One seat's services over one home. The same clock times the kernel, platform
/// service, configuration, permission cards and runtime.</summary>
public sealed class HostRuntime(Home home, IFiles files, IProcesses programs, ILoad load, IReadOnlyList<IDriver> drivers,
    Policy policy, TakeLeases leases, TimeProvider clock, TimeSpan retry)
{
    public static HostRuntime Create(Home home) =>
        Create(home, new SystemFiles(), new SystemProcesses(), new SystemLoad(), TimeProvider.System);

    // Both entries deploy the same services. Only the platform and clock change for scripted runs.
    public static HostRuntime Create(Home home, IFiles files, IProcesses programs, ILoad load, TimeProvider clock)
    {
        var lease = TimeSpan.FromSeconds(30);
        return new(home, files, programs, load, [new CodexDriver([], clock), new ClaudeDriver("", [], clock)],
            new(TimeSpan.FromSeconds(5)), new(lease, lease, lease), clock, TimeSpan.FromMilliseconds(100));
    }

    internal Func<string, IStore> OpenStore { get; init; } = path => new SqliteStore(path);
    internal Func<RecordWatch, RecordWatch>? Watch { get; init; }
    // The repository's and the person's declared programs find the person's profile as the host does.
    internal Daoris.Hal.Protocol.ProgramEnvironment Handed { get; init; } = Daoris.Hal.Protocol.ProgramEnvironment.OfHost();
    public long CopyBudgetBytes { get; init; } = 10L << 30;

    /// <summary>Publish a fresh stream for each replay. A restart is reported with its
    /// original cause. A failed open or failed drain ends the host instead of racing a retry. The entry names the seat.</summary>
    public async Task RunAsync(PressSeat seat, Action<HostWindow> opened, Action<RuntimeService.RestartRequired> report, CancellationToken quit)
    {
        using var held = home.TakeLock();
        var operations = new SeatOperations(seat);
        while (!quit.IsCancellationRequested && await RunOnceAsync(operations, opened, report, quit).ConfigureAwait(false)) { }
    }

    async Task<bool> RunOnceAsync(SeatOperations operations, Action<HostWindow> opened,
        Action<RuntimeService.RestartRequired> report, CancellationToken quit)
    {
        using var store = OpenStore(Path.Combine(home.Folder, "record.db"));
        await using var kernel = Microkernel.Open(store, clock, Wiring.Core.Charter, retry, leases.Direct);
        var members = Wiring.Core.Attach(kernel);
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(quit);
        using var views = new ViewService(store.Broadcasts, clock);
        ProviderAccounts? accounts = null;
        using var stop = new CancellationTokenSource();
        Dictionary<string, Task> readers = [];
        var running = Task.CompletedTask;
        HostWindow? stream = null;

        async Task RuntimeClosed()
        {
            stop.Cancel();
            try { await running.ConfigureAwait(false); }
            catch (RuntimeService.RestartRequired failure)
            {
                // Quit can win WhenAny while the runtime is still leaving its group.
                stream!.Restarting = true;
                report(failure);
            }
        }

        var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var copyLease = TimeSpan.FromMinutes(10);
        ValueTask<Handle> Attach(long id, CancellationToken until)
        {
            until.ThrowIfCancellationRequested();
            return new(kernel.Attach(id));
        }

        async Task<RuntimeService> StartAsync()
        {
            quit.ThrowIfCancellationRequested();
            using var claim = await RuntimeService.ClaimAsync(members[RuntimeService.Member.Name], home.Path.Text, Attach, drivers, policy, leases, clock, quit).ConfigureAwait(false);
            var until = claim.Starting;
            accounts = claim.ConnectAccounts(views.Accounts, closing.Token);
            // Each open owns cancellation and cleanup through its last commit.
            // Hal's independent act limit bounds concurrent file and process calls.
            var platform = await HalService.OpenAsync(members[HalService.Member.Name], files, programs, load, 4, leases.Runtime, clock, until).ConfigureAwait(false);
            readers.Add(HalService.Member.Name, platform.RunAsync());
            var configuration = await ConfigurationService.OpenAsync(members[ConfigurationService.Member.Name], Wiring.Core, home.Path.Text, leases.Queue, clock, until, claim.CheckLaunch, accounts)
                .ConfigureAwait(false);
            readers.Add(ConfigurationService.Member.Name, configuration.RunAsync());
            var records = await TaskHistory.OpenAsync(members[RecordService.Member.Name], store, leases.Runtime, clock, until).ConfigureAwait(false);
            readers.Add(RecordService.Member.Name, records.RunAsync());
            var admission = await AdmissionService.OpenAsync(members[AdmissionService.Member.Name], home.Path.Text, leases.Runtime, clock, until, views.Room)
                .ConfigureAwait(false);
            readers.Add(AdmissionService.Member.Name, admission.RunAsync());
            var plugins = await PluginService.OpenAsync(members[PluginService.Member.Name], TimeSpan.FromMinutes(10), clock,
                until, Handed).ConfigureAwait(false);
            readers.Add(PluginService.Member.Name, plugins.RunAsync());
            stream = await HostWindow.JoinAsync(members[WindowAsks.Member.Name], views, leases.Runtime, clock, closing.Token,
                operations, store, until, accounts, home.Path.Text, Handed).ConfigureAwait(false);
            stream.Admission = admission;
            readers.Add(WindowAsks.Member.Name, stream.ReadAsync(recovered.Task, Watch?.Invoke(views.Watch)));
            return await claim.OpenAsync(folder => FilePath.Parse(folder).Text, home.FolderComparer, OpenBlobs).ConfigureAwait(false);
        }

        // Recovery can settle a helper's large result before the first live turn.
        async Task<RuntimeService.ResultBlob> OpenBlobs(CancellationToken until)
        {
            var copies = await CopiesService.OpenAsync(members[CopiesService.Member.Name], home.Path.Text, CopyBudgetBytes,
                copyLease, clock, until, Handed).ConfigureAwait(false);
            readers.Add(CopiesService.Member.Name, copies.RunAsync());
            var blobs = new CopyClient(members[RuntimeService.Member.Name]);
            return (bytes, by, ct) => blobs.BlobAsync(home.Path.Text, bytes, by, ct);
        }

        try
        {
            var sessions = await StartAsync().ConfigureAwait(false);
            stream!.Sessions = sessions;
            running = sessions.RunAsync(stop.Token);
            readers.Add(RuntimeService.Member.Name, running);
            var map = await MapService.OpenAsync(members[MapService.Member.Name], copyLease, clock, quit,
                Handed).ConfigureAwait(false);
            readers.Add(MapService.Member.Name, map.RunAsync());
            var delivery = await DeliveryService.OpenAsync(members[DeliveryService.Member.Name], copyLease, clock, quit,
                Handed).ConfigureAwait(false);
            readers.Add(DeliveryService.Member.Name, delivery.RunAsync());
            var work = await WorkService.OpenAsync(members[WorkService.Member.Name], copyLease * 2, clock, quit).ConfigureAwait(false);
            readers.Add(WorkService.Member.Name, work.RunAsync());
            recovered.SetResult();
            var ended = Task.WhenAny(readers.Values);
            if (!ended.IsCompleted && !quit.IsCancellationRequested) opened(stream!);
            var finished = await ended.WaitAsync(quit).ConfigureAwait(false);
            if (finished.IsCompletedSuccessfully && !quit.IsCancellationRequested)
            {
                var name = readers.First(r => r.Value == finished).Key;
                throw new InvalidOperationException($"{name} stopped before quit");
            }
            // Closing callbacks can press the old window before the drain reports the loss.
            stream!.Restarting = running.Exception?.InnerException is RuntimeService.RestartRequired;
        }
        catch (OperationCanceledException) when (quit.IsCancellationRequested) { }
        catch (OperationCanceledException e) when (!recovered.Task.IsCompleted)
        {
            throw new TimeoutException("The services did not start before the runtime write deadline.", e);
        }
        finally
        {
            try
            {
                try
                {
                    closing.Cancel();
                    if (accounts is not null) await accounts.DisposeAsync().ConfigureAwait(false);
                }
                finally
                {
                    if (stream is null) await members[WindowAsks.Member.Name].DisposeAsync().ConfigureAwait(false);
                    else await stream.CloseAsync(RuntimeClosed()).ConfigureAwait(false);
                }
            }
            finally
            {
                // Hal reports exits through runtime shutdown and drains the programs here.
                // Runtime and started work stay attached until kernel disposal, before store disposal.
                await members[WorkService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[MapService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[RecordService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[DeliveryService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[PluginService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[ConfigurationService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[CopiesService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[AdmissionService.Member.Name].DisposeAsync().ConfigureAwait(false);
                await members[HalService.Member.Name].DisposeAsync().ConfigureAwait(false);
                readers.Remove(RuntimeService.Member.Name); // RuntimeClosed observes the restart.
                await Task.WhenAll(readers.Values).ConfigureAwait(false);
            }
        }
        return stream?.Restarting == true;
    }
}
