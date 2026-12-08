using Daoris.Drivers;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Sessions;
using Daoris.Map;
using Daoris.Plugins;
using Daoris.Work;
using Slots = Daoris.Copies.Copies;
using DeliveryUnit = Daoris.Delivery.Delivery;
using SessionManager = Daoris.Sessions.SessionManager;
using PluginsUnit = Daoris.Plugins.Plugins;
using WorkUnit = Daoris.Work.Work;

namespace Daoris.Host;

/// <summary>The units composed over one home: Work's implementations of the kernel's ports wired into Delivery and SessionManager. Opening them is
/// the recovery: Copies reconciles the slots it kept, and SessionManager reopens the sessions its home holds (a run's own look resumes it).</summary>
sealed class Units : IDisposable
{
    /// <summary>The agent a session builds with where its repository's casting names none.</summary>
    public static readonly AgentId Builder = AgentId.ClaudeCode;

    public readonly Accounts Accounts;
    public readonly ToolchainUpdater Updater;
    /// <summary>The installs and updates of the agents' adapters the provider list presses (the toolchain's own update, one kind at a time).</summary>
    public readonly AdapterJobs Jobs;
    public readonly AgentFleet Fleet;
    /// <summary>The accounts as rows; it also judges and words an account's sign-in, the verb's and the press's alike.</summary>
    public readonly AccountRows AccountRows;
    public readonly Slots Copies;
    public readonly WorkUnit Work;
    public readonly DeliveryUnit Delivery;
    /// <summary>Which repository depends on which (design 40): the assistant's report and the window's dependency rows read the same map.</summary>
    public readonly RepositoryMap Map;
    readonly MapRows mapRows;
    /// <summary>Text with the machine's paths (the repositories, the copies, the home, the user's) taken out: what any message that leaves for an agent or a row is passed through.</summary>
    public readonly Func<string, string> Scrubbed;
    readonly Scheduler machine;
    public readonly SessionManager SessionManager;
    /// <summary>Runs the role holders Work's casting names (a read-only inquiry each), so a question to a role is answered by its agent.</summary>
    public readonly HolderRunner Holders;
    /// <summary>Every actor of this home: the one place identities are minted.</summary>
    public readonly Actors Actors;
    /// <summary>A repository's set-up: its plan and Apply's repository steps, with the doctrine command shipped beside the host.</summary>
    public readonly Setup Setup;
    /// <summary>The units' facts routed, and the due times of their requests and timers (D387); the host runs its waiter.</summary>
    public readonly Bus Bus;
    /// <summary>The home's plugins: their install, grants and switches, the processes of those that speak, and the routes Delivery lands through.</summary>
    public readonly PluginsUnit Plugins;
    public readonly IReadOnlyList<IRowSource> Sources;
    /// <summary>Asks the map to read the registered repositories again in the background: only the files whose blob moved. Called at start, at registration and at a session's end.</summary>
    public readonly Action RefreshMap;
    public readonly Func<RepoId?, Task> RequestMap;

    /// <summary>What may hold a role cast at the machine: each agent this home knows that the window can add an account of, on any account or on one of its own.</summary>
    IReadOnlyList<(string Agent, string Account, string? Name)> Offers() => [.. Fleet.Known.SelectMany(a => new[] { (a.Id.Value, "any", (string?)null) }.Concat(Accounts.Of(a.Id).Select(x => (a.Id.Value, x.Id.Value, (string?)x.Tag))))];

    public Units(Home home, Action<string> log, CancellationToken life, string? profile = null, Action<string>? openFolder = null, Action<string>? openLink = null)
    {
        var clock = TimeProvider.System;
        var toolchain = new Toolchain(home.Folder);
        var tools = new HeldProcesses(home.Sub("agents/held"), log);   // the agents' own records: an update keeps the version a running agent uses
        Updater = new ToolchainUpdater(toolchain, Knobs.Registry(log) is { } registry ? new FolderRegistry(registry) : new NpmInstaller(tools, log), tools, clock);
        Jobs = new AdapterJobs(Updater, toolchain, clock, log);
        Accounts = new Accounts(new FileStore(home.Sub("agents/accounts")), clock, profile, OperatingSystem.IsWindows() ? new Dpapi() : null);   // a key the owner pastes is sealed by the system's protection
        // What may run now: one in-memory scheduler for this host, asked by Copies, Delivery and the agents' fleet.
        machine = new Scheduler(OperatingSystem.IsWindows() ? new WindowsMachine() : new Unmeasured(Environment.ProcessorCount), clock, new FileStore(home.Sub("machine")));
        // A sign-in never installs: the adapter is installed first, from the provider list (the toolchain's own update).
        Fleet = new AgentFleet(Accounts, tools, clock, new AgentFleetOptions { Toolchain = toolchain, Log = log, Scheduler = machine, Scratch = home.Sub("agents/launch") });   // a launch's own files: no home's, no copy's
        Func<RepoId, string> locate = repo => home.Repositories().TryGetValue(repo.Value, out var path) ? path : throw new ArgumentException($"no repository named {repo.Value}");
        Copies = new Slots(new CopiesOptions(locate, home.Sub("copies/slots"), home.Sub("copies/state"), clock) { OpenFolder = openFolder, Scheduler = machine, Processes = new HeldProcesses(home.Sub("copies/held"), log) });
        Actors = new Actors(home.Sub("actors"), clock);   // a new epoch: the actors of the one before are ended as interrupted
        Bus = new Bus(home.Sub("bus"), clock, Actors.Mint(ActorKind.Job, null, new ActorScope("bus")), log);
        Work = new WorkUnit(new WorkOptions(home.Sub("work"), Bus, clock, Actors) {
            Gone = run => Delivery?.Gone(run) == true,   // a run's ended questions leave with its row
            PlaceOf = repo => $"machine/{repo.Value}",   // a repository's place, where its set-up casts its roles and the gate decides its parts
            Area = new CopyArea(),   // where a rule's `{repo}/` token is placed: inside a session's copy
            Machine = ([Assistant.Role], Offers),   // the assistant is cast at the machine, by the Settings form
            Start = (session, repo) => SessionManager!.StartPart(session, repo),   // outside the bus's handler (a start may take minutes), for the host's life; a start that fails is tried again, or the session given up
            Scheduler = machine,   // a holder waiting for the machine says so on its question's row
        });
        Accounts.Changed += () => _ = Task.Run(Work.RefreshSettings);   // never inside the writer's call
        var seats = new Seats(Work);
        Plugins = new PluginsUnit(new PluginOptions(home.Sub("plugins"), Bus, Actors, clock, Work.Access) { Log = log, Processes = new HeldProcesses(home.Sub("plugins/held"), log) });
        Delivery = new DeliveryUnit(new DeliveryOptions(Copies, locate, home.Sub("delivery"), machine, clock)
        {
            Processes = new HeldProcesses(home.Sub("delivery/held"), log),
            Reviews = new Reviews(Work, seats, clock), Permits = Work.Access, Actors = Actors,   // a review asked, and a landing judged, at the place of the run's repository
            Seats = seats,
            Inquirer = new AgentInquirer(Fleet),
            Bus = Bus,
            Self = Actors.Mint(ActorKind.Job, null, new ActorScope("delivery")),
            Routes = Plugins,
        });
        SessionManager = new SessionManager(new SessionManagerOptions(Work, Delivery, Copies, Fleet, home.Sub("lines"), Builder, Actors)
        {
            Clock = clock,
            Turn = () => Work.Turn,   // a session asks the supervisor at its repository's place, for a holder's turn
            Seats = seats,
            Accounts = new FleetAccounts(Accounts),
            Scheduler = machine,   // a session whose next part waits for the machine looks again at its change
            AccountTag = id => Accounts.List().FirstOrDefault(a => a.Id == id)?.Tag ?? id.Value,
            Bus = Bus,
            Log = log,
            Known = name => home.Repositories().ContainsKey(name),
        });
        Scrubbed = text => home.Repositories().Values.Append(home.Sub("copies")).Append(home.Folder).Aggregate(text, (said, folder) => CopyPaths.Scrubbed(said, folder));
        Map = new RepositoryMap(new MapOptions(Copies, () => [.. home.Repositories().Keys.Order(StringComparer.Ordinal).Select(name => new RepoId(name))], home.Sub("map"), clock)
        {
            Line = repo => { try { return Delivery.LineOf(repo); } catch (Exception e) when (e is DeclarationRefused or System.Text.Json.JsonException or ArgumentException) { return "main"; } },
            Scrub = Scrubbed,   // a declaration that cannot be read leaves the line as Delivery defaults it
        });
        RequestMap = repo => Map.Request(log, life, repo);   // one refresh at a time and at most one behind it, however many triggers
        RefreshMap = () => _ = RequestMap(null);
        mapRows = new MapRows(Map, clock, repo => RequestMap(repo), Work.Access, Actors);
        Work.Exited += RefreshMap;   // a session's end (a landing moves a line before it): the map reads again where a tip moved
        RefreshMap();
        Holders = new HolderRunner(Work, new AgentInquirer(Fleet), clock, new HolderOptions(place =>
            home.Repositories().TryGetValue(place.Split('/').Last(), out var path) ? path : Directory.CreateDirectory(home.Sub("holders")).FullName) { Log = log });   // a holder reads the repository its place names, else a folder of its own
        foreach (var (session, repo) in Work.Open()) SessionManager.StartPart(session, repo);   // every ledger session opened and not exited: one the manager holds no session for yet (a host's end cut short its start, or nobody began it) starts, one it holds is that session
        AccountRows = new AccountRows(Accounts, Fleet, clock) { Installed = Fleet.Installed, OpenLink = openLink };
        Jobs.Changed += () => _ = Task.Run(AccountRows.Refresh);   // an adapter installed or removed changes what a card offers
        Setup = new Setup(new DoctrineCommand(new HeldProcesses(home.Sub("setup/held"), log)), Copies.PushAsync, seats);
        Sources = [AccountRows, Copies.Rows, .. Work.Rows, Delivery.Rows, SessionManager.Rows, mapRows, Plugins.Rows, Plugins.Served, new StalledRows(Bus, clock), new MachineRows(machine, clock, id => Work.WordsOfSessions().GetValueOrDefault(id)?.Title)];
    }

    /// <summary>Ends the sessions' parts as the end of the process would, and lets go of what the units hold.</summary>
    public void Dispose()
    {
        mapRows.Dispose();
        SessionManager.Dispose();
        Delivery.Dispose();
        Plugins.DisposeAsync().AsTask().GetAwaiter().GetResult();   // ends the plugins' processes
        Work.Dispose();
        Fleet.Dispose();
        Copies.Dispose();
        machine.Dispose();
    }
}
