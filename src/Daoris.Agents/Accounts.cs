using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>An account as judged now. Windows are those that hold now (the judge's one rule): one past its reset is not among them.</summary>
public sealed record AccountView(AccountId Id, AgentId Agent, string Name, DateTimeOffset Added, bool On, bool AllowExtra, AccountState State,
    DateTimeOffset? RetryAt, string? Note, IReadOnlyList<WindowFact> Windows, double Used, DateTimeOffset? LimitedUntil, string? Plan = null, DateTimeOffset? SignedInAt = null);

internal sealed record AccountsFile(IReadOnlyList<AccountFact> Accounts);

/// <summary>The owner's accounts, as latest facts in one file. Nothing is kept as history and no state is stored: the state of an
/// account is read from its facts at the time asked. Five things change facts: a switch, a limit message, a readout, a start's
/// result and the clock.</summary>
public sealed class Accounts
{
    const string FileName = "accounts", ConversationsFileName = "conversations";

    readonly FileStore store;
    readonly IClock clock;

    /// <summary>`profile` is where the machine's own sign-ins are kept (the user's profile folder when none is given).</summary>
    public Accounts(FileStore store, IClock clock, string? profile = null) : this(store, clock, profile is null ? AgentAdapter.Shipped : AgentAdapter.ShippedIn(profile)) { }

    internal Accounts(FileStore store, IClock clock, IReadOnlyList<AgentAdapter> adapters)
    {
        this.store = store;
        this.clock = clock;
        Adapters = adapters;
    }

    /// <summary>The agents these accounts serve: the shipped ones, and any a test registers.</summary>
    internal IReadOnlyList<AgentAdapter> Adapters { get; }

    internal AgentAdapter? Adapter(AgentId id) => Adapters.FirstOrDefault(a => a.Id == id);

    internal AgentAdapter AdapterOf(AccountFact fact) => Adapters.First(a => a.AccountKey == fact.Agent);

    /// <summary>The account a conversation was started under, where it lives in that account's home; null for one never seen.</summary>
    internal AccountId? OwnerOf(string conversation) =>
        store.Read<Dictionary<string, string>>(ConversationsFileName)?.GetValueOrDefault(conversation) is { } id ? new AccountId(id) : null;

    internal void Remember(string conversation, AccountId account)
    {
        using var _ = store.Lock(ConversationsFileName, LockWait);
        var known = store.Read<Dictionary<string, string>>(ConversationsFileName) ?? [];
        known[conversation] = account.Value;
        store.Write(ConversationsFileName, known);
    }

    static readonly TimeSpan LockWait = TimeSpan.FromSeconds(10);
    static readonly TimeSpan[] Backoff = new[] { 1, 2, 4, 8, 16 }.Select(m => TimeSpan.FromMinutes(m)).ToArray();

    /// <summary>Where the agent keeps the machine's own sign-in, for an account that uses it; null for a kind signed in by a key.</summary>
    public string? MachineHomeOf(AgentId agent) => (Adapter(agent) ?? throw new ArgumentException($"unknown agent '{agent.Value}'; known: {Names()}", nameof(agent))).MachineHome;

    /// <summary>Adds an account of an agent in a folder it owns, which no other account holds: two accounts on one folder are one sign-in and one
    /// quota counted twice. It is on and not yet known to be signed in.</summary>
    public AccountId Add(AgentId agent, string name, string folder)
    {
        var adapter = Adapter(agent) ?? throw new ArgumentException($"unknown agent '{agent.Value}'; known: {Names()}", nameof(agent));
        var full = Path.GetFullPath(folder);
        if (Read().FirstOrDefault(a => string.Equals(Path.GetFullPath(a.Folder), full, StringComparison.OrdinalIgnoreCase)) is { } holder)
            throw new ArgumentException($"account '{holder.Name}' already keeps its sign-in in that folder");
        var id = $"acct-{Guid.NewGuid().ToString("N")[..8]}";
        Change(list => list.Add(new AccountFact(id, adapter.AccountKey, name, folder, clock.Now, On: true, SignedIn: false, AllowExtra: false,
            FailCount: 0, RetryAt: null, Note: null, Windows: [])));
        return new AccountId(id);
    }

    public IReadOnlyList<AccountView> List()
    {
        var now = clock.Now;
        return Load().Select(a => new AccountView(new AccountId(a.Id), new AgentId(a.Agent), a.Name, a.Added, a.On, a.AllowExtra,
            AccountJudge.State(a, now), a.RetryAt, a.Note, [.. AccountJudge.Live(a, now)], AccountJudge.UsedShare(a, now), AccountJudge.LimitedUntil(a, now), a.Plan, a.SignedInAt)).ToList();
    }

    /// <summary>The accounts an agent runs under, in the order they were added, each as judged now.</summary>
    public IReadOnlyList<AccountView> Of(AgentId agent)
    {
        var key = (Adapter(agent) ?? throw new ArgumentException($"unknown agent '{agent.Value}'; known: {Names()}", nameof(agent))).AccountKey;
        return [.. List().Where(a => a.Agent.Value == key)];
    }

    internal AccountFact Fact(AccountId account) =>
        Load().FirstOrDefault(a => a.Id == account.Value) ?? throw new KeyNotFoundException($"no account '{account.Value}'");

    public AccountId? Choose(AgentId agent, string? family)
    {
        var adapter = Adapter(agent) ?? throw new ArgumentException($"unknown agent '{agent.Value}'; known: {Names()}", nameof(agent));
        return AccountJudge.Choose(Load(), adapter.AccountKey, family, clock.Now) is { } chosen ? new AccountId(chosen.Id) : null;
    }

    /// <summary>Off tears nothing down. On clears the stored wait and failures, so the account is choosable at once.</summary>
    public void Switch(AccountId account, bool on) => Update(account, a => on ? a with { On = true, FailCount = 0, RetryAt = null } : a with { On = false });

    public void AllowExtra(AccountId account, bool allowed) => Update(account, a => a with { AllowExtra = allowed });

    public void Record(AccountId account, RunFact fact) => Update(account, a => Apply(a, fact));

    static AccountFact Apply(AccountFact a, RunFact fact) => fact switch
    {
        Limited l => a with
        {
            Note = l.Raw,
            Windows = With(a.Windows, new WindowFact(l.Family is null ? AccountJudge.LimitWindow : AccountJudge.FamilyPrefix + l.Family, 1,
                l.ResetsAt ?? ResetClause.LiftsAt(null, l.At), l.At, "message")),
        },
        SignedOut s => a with { SignedIn = false, Note = s.Raw },
        SignedIn s => a with { SignedIn = true, Note = null, SignedInAt = s.At },
        Used u => a with { Plan = u.Plan ?? a.Plan, Windows = u.Windows.Aggregate(a.Windows, (windows, w) => With(windows, new WindowFact(w.Window, w.UsedShare, w.ResetsAt, u.At, "readout"))) },
        Ended { Kind: EndKind.Done } => a with { SignedIn = true, FailCount = 0, RetryAt = null },
        Ended { Kind: EndKind.Access } e => a with { SignedIn = false, Note = e.Raw },
        Ended { Kind: EndKind.Transient or EndKind.Fatal } e => a with
        {
            FailCount = a.FailCount + 1,
            RetryAt = e.At + Backoff[Math.Min(a.FailCount, Backoff.Length - 1)],
            Note = e.Raw,
        },
        _ => a,
    };

    static IReadOnlyList<WindowFact> With(IReadOnlyList<WindowFact> windows, WindowFact window) =>
        [.. windows.Where(w => w.Window != window.Window), window];

    string Names() => string.Join(", ", Adapters.Select(a => a.Id.Value));

    // A read meets no write half done: a reader that met the file mid-replace would see no accounts at all.
    List<AccountFact> Load()
    {
        using var _ = store.Lock(FileName, LockWait);
        return Read();
    }

    List<AccountFact> Read() => [.. store.Read<AccountsFile>(FileName)?.Accounts ?? []];

    void Update(AccountId account, Func<AccountFact, AccountFact> change) =>
        Change(list =>
        {
            var at = list.FindIndex(a => a.Id == account.Value);
            if (at < 0) throw new KeyNotFoundException($"no account '{account.Value}'");
            list[at] = change(list[at]);
        });

    void Change(Action<List<AccountFact>> change)
    {
        using (store.Lock(FileName, LockWait))
        {
            var list = Read();
            change(list);
            store.Write(FileName, new AccountsFile(list));
        }
        Changed?.Invoke();
    }

    /// <summary>Raised after every write, for the rows that show these accounts and the lines that wait on one.</summary>
    public event Action? Changed;
}

/// <summary>The accounts as the scheduler's makers' port reads them: an agent's sessions wait while every account that could run them is at its limit, until the first is believed open.
/// It reads a snapshot in memory (the scheduler asks under its own lock), taken again at each change of an account; <see cref="Moved"/> is raised only where a limit state moved. A snapshot that
/// could not be read says no limit is known.</summary>
public sealed class MakerLimits : IMakers
{
    readonly Accounts accounts;
    volatile IReadOnlyList<AccountView> view = [];
    string seen = "";

    public MakerLimits(Accounts accounts)
    {
        this.accounts = accounts;
        Refresh();
        accounts.Changed += Refresh;
    }

    public event Action? Moved;

    void Refresh()
    {
        IReadOnlyList<AccountView> now;
        try { now = accounts.List(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { now = []; }
        view = now;
        var key = string.Join(";", now.Select(a => $"{a.Id.Value}:{a.State}:{a.LimitedUntil:O}"));
        bool moved;
        lock (this) { moved = key != seen; seen = key; }
        if (moved) Moved?.Invoke();
    }

    public DateTimeOffset? LimitedUntil(string maker, string? account)
    {
        var of = view.Where(a => a.Agent.Value == maker && (account is null || a.Id.Value == account)).ToList();
        return of.Any(a => a.State is AccountState.Ready or AccountState.NearLimit) ? null : of.Where(a => a.State == AccountState.Limited).Min(a => a.LimitedUntil);
    }
}
