using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Plugins;
using Daoris.Records;
using Daoris.Repositories;
using Daoris.Runtime;
using Daoris.Views;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>One seat's services over one home. The build gives its own extensions, and the home's installed ones follow them. The
/// same clock times the kernel, platform service, configuration, permission cards, runtime and extensions.</summary>
public sealed class HostRuntime(Home home, IReadOnlyList<IExtension> build,
    Policy policy, TakeLeases leases, TimeProvider clock, TimeSpan retry)
{
    public static HostRuntime Create(Home home, IReadOnlyList<IExtension> build, TimeProvider clock)
    {
        var lease = TimeSpan.FromSeconds(30);
        return new(home, build,
            new(TimeSpan.FromSeconds(5)), new(lease, lease, lease), clock, TimeSpan.FromMilliseconds(100));
    }

    /// <summary>The native plugins of this home. Listing, installing or removing one starts nothing.</summary>
    public Extensions Extensions { get; internal init; } = new(home) { Descriptions = [.. build.OfType<IDescription>()] };
    internal Func<string, IStore> OpenStore { get; init; } = path => new SqliteStore(path);
    internal Func<RecordWatch, RecordWatch>? Watch { get; init; }
    public long CopyBudgetBytes { get; init; } = 10L << 30;

    /// <summary>Bring an earlier home into a new folder, with neither of them open (note 227). This one is not touched.</summary>
    internal Task<IReadOnlyList<Words>> ImportAsync(string from, string to, Catalogue language, Action<Words> said, CancellationToken quit) =>
        new Import(Home.Resolve(home.Platform, from), Home.Resolve(home.Platform, to), clock, language, said, quit).RunAsync();

    /// <summary>The same for this home, into the folder where the next start finds it by itself (<see cref="Home.OpeningAsync"/>).</summary>
    public Task<IReadOnlyList<Words>> ImportAsync(Home into, Catalogue language, Action<Words> said, CancellationToken quit) =>
        new Import(home, into, clock, language, said, quit, "import.opens").RunAsync();

    /// <summary>Publish a fresh stream for each replay. A restart is reported with its
    /// original cause. A failed open or failed drain ends the host instead of racing a retry. The entry names the seat.
    /// The home is held first, then its extensions compose the system, and only then does its record open.</summary>
    public async Task RunAsync(PressSeat seat, Action<HostWindow> opened, Action<RuntimeService.RestartRequired> report, CancellationToken quit)
    {
        using var held = await home.HoldAsync().ConfigureAwait(false);
        await home.CheckCompleteAsync().ConfigureAwait(false);
        Composition system;
        try { system = await Composition.ComposeAsync(home, Extensions, build, clock, quit).ConfigureAwait(false); }
        catch (OperationCanceledException) when (quit.IsCancellationRequested) { return; }
        var operations = new SeatOperations(seat);
        while (!quit.IsCancellationRequested && await RunOnceAsync(system, operations, opened, report, quit).ConfigureAwait(false)) { }
    }

    async Task<bool> RunOnceAsync(Composition system, SeatOperations operations, Action<HostWindow> opened,
        Action<RuntimeService.RestartRequired> report, CancellationToken quit)
    {
        var paths = system.Platform.Paths;
        var folders = paths.FolderComparer;
        var names = system.Platform.Processes.VariableNames;
        var variables = StringComparer.FromComparison(names);
        // A maker's program signs in where it does without Daoris. A second sign-in is kept in this home, so nobody has to find a folder for it and the
        // person's own stays as it is.
        var person = new PersonPrograms(new ProgramEnvironment(system.Platform.ProgramEnvironment, names).Profile is { } profile ? paths.Portable(profile) : null)
            { Separate = (home.Path / "accounts").Text };
        using var store = OpenStore(home.File(Home.Record));
        await using var kernel = Microkernel.Open(store, clock, system.Wiring.Charter, retry, leases.Direct);
        var members = system.Wiring.Attach(kernel);
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(quit);
        using var views = new ViewService(store.Broadcasts, clock, system.Displays, store.Get);
        ProviderAccounts? accounts = null;
        using var stop = new CancellationTokenSource();
        Dictionary<string, Task> readers = [];
        var running = Task.CompletedTask;
        HostWindow? stream = null;
        var extensions = new ExtensionService(new(members[ExtensionProtocol.Member.Name], clock, leases.Runtime, policy.Backoff), Extensions, system, members,
            kernel.Attach, closing.Token);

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
            using var claim = await RuntimeService.ClaimAsync(members[RuntimeService.Member.Name], home.Path.Text, Attach, system.Drivers, policy, leases, clock, variables, quit).ConfigureAwait(false);
            var until = claim.Starting;
            accounts = claim.ConnectAccounts(views.Accounts, closing.Token);
            accounts.Book.Person = person;
            // Each open owns cancellation and cleanup through its last commit.
            // Hal's own limits bound concurrent file calls and process calls, each apart.
            var platform = await HalService.OpenAsync(members[HalService.Member.Name], system.Platform.Files, system.Platform.Processes, system.Platform.Load, 4, leases.Runtime, clock, until,
                system.Platform.Repositories, () => system.Platform.ProgramEnvironment).ConfigureAwait(false);
            readers.Add(HalService.Member.Name, platform.RunAsync());
            var configuration = await ConfigurationService.OpenAsync(members[ConfigurationService.Member.Name], system.Wiring, home.Path.Text, leases.Queue, clock, folders, variables, paths.Portable, until, claim.CheckLaunch, accounts)
                .ConfigureAwait(false);
            readers.Add(ConfigurationService.Member.Name, configuration.RunAsync());
            var records = await RecordService.OpenAsync(members[RecordService.Member.Name], store, TaskHistory.Watched, TaskHistory.Project(), leases.Runtime, clock, until).ConfigureAwait(false);
            readers.Add(RecordService.Member.Name, records.RunAsync());
            var admission = await AdmissionService.OpenAsync(members[AdmissionService.Member.Name], home.Path.Text, leases.Runtime, clock, until, views.Room)
                .ConfigureAwait(false);
            readers.Add(AdmissionService.Member.Name, admission.RunAsync());
            stream = await HostWindow.JoinAsync(members[WindowAsks.Member.Name], views, leases.Runtime, clock, closing.Token,
                operations, store, until, paths, accounts, home.Path.Text).ConfigureAwait(false);
            stream.Admission = admission;
            stream.Extensions = extensions;
            readers.Add(WindowAsks.Member.Name, stream.ReadAsync(recovered.Task, Watch?.Invoke(views.Watch)));
            return await claim.OpenAsync(paths.Folder, folders, paths.ReportedFile, CopySettings.ForProgramAsync,
                (hal, folder, by, ct) => SiteCopies.ManagedAsync(paths.NativeSite, hal, folder, by, ct)).ConfigureAwait(false);
        }

        try
        {
            var sessions = await StartAsync().ConfigureAwait(false);
            stream!.Sessions = sessions;
            running = sessions.RunAsync(stop.Token);
            readers.Add(RuntimeService.Member.Name, running);
            // It reads the whole record, however long that has grown, so it takes none of the time the runtime has to answer what it claimed.
            // A tool call made before it is there waits in its group.
            var plugins = await PluginService.OpenAsync(members[PluginService.Member.Name], home.Path.Text, system.Formats, TimeSpan.FromMinutes(10), clock,
                quit).ConfigureAwait(false);
            readers.Add(PluginService.Member.Name, plugins.RunAsync());
            // It first finishes the returns the last run left, which can take Git a while. The sessions need nothing of it and are at work by now.
            var copies = await CopiesService.OpenAsync(members[CopiesService.Member.Name], home.Path.Text, CopyBudgetBytes,
                copyLease, clock, quit, paths.Portable, paths.NativeSite).ConfigureAwait(false);
            readers.Add(CopiesService.Member.Name, copies.RunAsync());
            var map = await MapService.OpenAsync(members[MapService.Member.Name], copyLease, clock, quit).ConfigureAwait(false);
            readers.Add(MapService.Member.Name, map.RunAsync());
            var delivery = await DeliveryService.OpenAsync(members[DeliveryService.Member.Name], copyLease, clock, quit,
                paths.NativeSite).ConfigureAwait(false);
            readers.Add(DeliveryService.Member.Name, delivery.RunAsync());
            var work = await WorkService.OpenAsync(members[Team.Member.Name], copyLease * 2, clock, folders, quit).ConfigureAwait(false);
            readers.Add(Team.Member.Name, work.RunAsync());
            recovered.SetResult();
            await extensions.OpenAsync().ConfigureAwait(false);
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
                // An extension's service may still ask the core for something, so it goes before any of them.
                try { await extensions.CloseAsync().ConfigureAwait(false); }
                finally { await DrainAsync().ConfigureAwait(false); }
            }

            async Task DrainAsync()
            {
                // Hal reports exits through runtime shutdown and drains the programs here.
                // Runtime and started work stay attached until kernel disposal, before store disposal.
                Service[] drain = [Team.Member, MapService.Member, RecordService.Member, DeliveryService.Member,
                    PluginService.Member, ConfigurationService.Member, CopiesService.Member, AdmissionService.Member, HalService.Member];
                foreach (var service in drain) await members[service.Name].DisposeAsync().ConfigureAwait(false);
                readers.Remove(RuntimeService.Member.Name); // RuntimeClosed observes the restart.
                await Task.WhenAll(readers.Values).ConfigureAwait(false);
            }
        }
        return stream?.Restarting == true;
    }
}
