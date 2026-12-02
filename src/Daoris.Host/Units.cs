using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Lines;
using Daoris.Plugins;
using Daoris.Work;
using Slots = Daoris.Copies.Copies;
using DeliveryUnit = Daoris.Delivery.Delivery;
using LinesUnit = Daoris.Lines.Lines;
using PluginsUnit = Daoris.Plugins.Plugins;
using WorkUnit = Daoris.Work.Work;

namespace Daoris.Host;

/// <summary>The units composed over one home: Work's implementations of the kernel's ports wired into Delivery and Lines. Opening them is
/// the recovery: Copies reconciles the slots it kept, and Lines reopens the lines its home holds (a run's own look resumes it).</summary>
sealed class Units : IDisposable
{
    /// <summary>The agent every line builds with, and its family: the one source a set-up's warnings and Delivery's choice of a reader read (a builder chosen per run after a hand-over is not yet one).</summary>
    public static readonly AgentId Builder = AgentId.ClaudeCode;
    static readonly string BuildersFamily = Families.Of(Builder);

    public readonly Accounts Accounts;
    public readonly ToolchainUpdater Updater;
    public readonly AgentFleet Fleet;
    /// <summary>The accounts as rows; it also judges and words an account's sign-in, the verb's and the press's alike.</summary>
    public readonly AccountRows AccountRows;
    public readonly Slots Copies;
    public readonly WorkUnit Work;
    public readonly DeliveryUnit Delivery;
    public readonly LinesUnit Lines;
    /// <summary>Runs the role holders Work's casting names (a read-only inquiry each), so a question to a role is answered by its agent.</summary>
    public readonly HolderRunner Holders;
    /// <summary>Turns an ask into quests and starts their lines: through the intake role where one is cast (its answer does it), else one quest for the named repository.</summary>
    public readonly Intake Intake;
    /// <summary>Every actor of this home: the one place identities are minted.</summary>
    public readonly Actors Actors;
    /// <summary>A repository's set-up: its plan and Apply's repository steps, with the doctrine command shipped beside the host.</summary>
    public readonly Setup Setup;
    /// <summary>The units' facts routed, and the due times of their requests and timers (D387); the host runs its waiter.</summary>
    public readonly Bus Bus;
    /// <summary>The home's plugins: their install, grants and switches, the processes of those that speak, and the routes Delivery lands through.</summary>
    public readonly PluginsUnit Plugins;
    /// <summary>The owner's secrets, each handed to the plugins granted it and to nothing else (D389); what it is granted to is read from the plugins.</summary>
    public readonly Daoris.Secrets.Secrets Secrets;
    public readonly IReadOnlyList<IRowSource> Sources;

    public Units(Home home, Action<string> log, CancellationToken life, string? profile = null, Action<string>? openFolder = null)
    {
        var clock = new SystemClock();
        var toolchain = new Toolchain(home.Folder);
        var tools = new HeldProcesses(home.Sub("agents/held"), clock);   // the agents' own records: an update keeps the version a running agent uses
        Updater = new ToolchainUpdater(toolchain, Knobs.Registry(log) is { } registry ? new FolderRegistry(registry) : new NpmInstaller(tools, log), tools, clock);
        Accounts = new Accounts(new FileStore(home.Sub("agents/accounts")), clock, profile);
        Fleet = new AgentFleet(Accounts, tools, clock, new AgentFleetOptions { Toolchain = toolchain });
        var places = new Places(OfRepo: repo => $"machine/{repo.Value}");   // a repository's place, where its set-up casts its roles
        Func<RepoId, string> locate = repo => home.Repositories().TryGetValue(repo.Value, out var path) ? path : throw new ArgumentException($"no repository named {repo.Value}");
        Copies = new Slots(new CopiesOptions(locate, home.Sub("copies/slots"), home.Sub("copies/state"), clock) { OpenFolder = openFolder });
        Actors = new Actors(home.Sub("actors"), clock);   // a new epoch: the actors of the one before are ended as interrupted
        Bus = new Bus(home.Sub("bus"), clock, Actors.Mint(ActorKind.Job, null, false, new ActorScope("bus")), log);
        Work = new WorkUnit(new WorkOptions(home.Sub("work"), Bus, clock, Actors) { Gone = run => Delivery?.Gone(run) == true });   // a run's ended questions leave with its row
        Secrets = new Daoris.Secrets.Secrets(new Daoris.Secrets.SecretOptions(home.Sub("secrets"), clock)
        {
            GrantedTo = name => Plugins?.GrantedTo(name) ?? [],
            Changed = name => Plugins?.SecretChanged(name),   // a running plugin that names it is ended, and asks again
        });
        Plugins = new PluginsUnit(new PluginOptions(home.Sub("plugins"), Bus, Actors, clock) { Log = log, Secrets = Secrets, Granted = Secrets.Refresh });
        Delivery = new DeliveryUnit(new DeliveryOptions(Copies, locate, home.Sub("delivery/runs"), new Leases(new FileStore(home.Sub("delivery/leases")), clock), clock)
        {
            Agents = Fleet,
            Held = new HeldProcesses(home.Sub("delivery/held"), clock),
            Answerers = new Answerers(Work, places, clock),   // a requirement asked, and a landing judged, at the place of the run's repository
            Casting = new Casts(Work, places),
            BuilderFamily = _ => BuildersFamily,
            Bus = Bus,
            Self = Actors.Mint(ActorKind.Job, null, false, new ActorScope("delivery")),
            Routes = Plugins,
        });
        Lines = new LinesUnit(new LinesOptions(Work, Delivery, Copies, Fleet, home.Sub("lines"), Builder, Actors)
        {
            Clock = clock,
            Supervision = new SupervisorQuestions(Work, places, clock),   // a line asks the supervisor at its repository's place
            Casting = new Casts(Work, places),
            Accounts = new FleetAccounts(Accounts),
            AccountName = id => Accounts.List().FirstOrDefault(a => a.Id == id)?.Name ?? id.Value,
            Bus = Bus,
            Known = name => home.Repositories().ContainsKey(name),
            StartQuest = (quest, repo) => { StartLine(quest, repo); return Task.CompletedTask; },   // a builder's linked quest starts as the intake's do
        });
        Holders = new HolderRunner(Work, new AgentInquirer(Fleet), clock, new HolderOptions(place =>
            home.Repositories().TryGetValue(place.Split('/').Last(), out var path) ? path : Directory.CreateDirectory(home.Sub("holders")).FullName) { Log = log });   // a holder reads the repository its place names, else a folder of its own
        // The quests an ask became start their lines outside the bus's handler (a start may take minutes), for the host's life; a quest heard again is
        // the line it already has.
        Intake = new Intake(Work, clock, (routed, _) =>
        {
            foreach (var (repo, quest) in routed) StartLine(quest, repo);
            return Task.CompletedTask;
        }, places: places);   // a piece routed elsewhere is judged at its repository's place
        void StartLine(QuestId quest, RepoId repo) => Lines!.StartAsync(quest, repo, life).ContinueWith(started =>   // the lines exist before any of them can publish
        {
            if (started.IsFaulted) log($"quest {quest.Value} is published but its line did not start: {started.Exception!.GetBaseException().Message}");
        }, TaskScheduler.Default);
        foreach (var (quest, repo) in Work.Held(LinesUnit.Taker)) StartLine(quest, repo);   // a start a host's end cut short goes on; a line held is itself
        AccountRows = new AccountRows(Accounts, Fleet, clock);
        Setup = new Setup(new DoctrineCommand(new HeldProcesses(home.Sub("setup/held"), clock)), Copies.PushAsync, new Casts(Work, places), _ => BuildersFamily);
        Sources = [AccountRows, Copies.Rows, .. Work.Rows, Delivery.Rows, Lines.Rows, Plugins.Rows, Plugins.Served, Secrets.Rows, new StalledRows(Bus)];   // the last: each subject the bus parked
    }

    /// <summary>Ends the lines' parts as the end of the process would, and lets go of what the units hold.</summary>
    public void Dispose()
    {
        Intake.Dispose();
        Lines.Dispose();
        Delivery.Dispose();
        Plugins.DisposeAsync().AsTask().GetAwaiter().GetResult();   // ends the plugins' processes
        Work.Dispose();
        Fleet.Dispose();
        Copies.Dispose();
    }
}
