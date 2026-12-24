using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>The accounts a host holds with every provider it has a driver for: where each one's sign-in lives, what its provider last said of it, and the
/// one check or sign-in at work on it, whoever uses it. The driver knows its provider's program and words. What may run on an account is the
/// host's to decide, from these readings.</summary>
public sealed partial class AccountBook(IReadOnlyDictionary<string, (IDriver Driver, Card Card)> providers, IAccountHost host, TimeProvider clock,
    Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) : IAsyncDisposable
{
    sealed class Slot(string provider, Account account, AccountAccess? access, AccountReading state)
    {
        public string Provider => provider;
        public AccountAccess? Access => access;
        public Account Definition => account;
        public CancellationTokenSource? Stop;
        public AccountReading State = state;
        /// <summary>What stood before the operation under way, which a later one in its place goes back to as well.</summary>
        public AccountReading Before = state;
        public AccountAttempt? Process;
        public Task Work = Task.CompletedTask;
    }

    readonly Lock gate = new();
    readonly CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(closing);
    Dictionary<(string Provider, string Name), Slot> slots = [];
    readonly List<Slot> apart = [];
    // Their definition is gone, and a program of theirs may still be ending.
    readonly List<Slot> leaving = [];
    /// <summary>What an account here uses where it names no home. Without it such an account needs one written down.</summary>
    public PersonPrograms? Person { get; set; }

    // None for a host with no other system beside it.
    ProgramSites? known;

    /// <summary>The accounts in force, in their order. One whose definition stands keeps its reading and the work on it.
    /// The work on one that changed or left ends.</summary>
    public void Configure(IEnumerable<(string Provider, Account Account)> accounts)
    {
        lock (gate)
        {
            if (closed) return;
            Dictionary<(string, string), Slot> next = [];
            Slot[] held = [.. slots.Values, .. apart];
            foreach (var (provider, account) in accounts)
            {
                var key = (provider, account.Name);
                next[key] = slots.TryGetValue(key, out var prior) && prior.Definition.Enabled == account.Enabled &&
                    prior.Definition.Site == account.Site && prior.Definition.Env.SequenceEqual(account.Env)
                    ? prior : Open(provider, account);
            }
            apart.Clear();
            slots = next;
            leaving.RemoveAll(old => old.Work.IsCompleted);
            foreach (var old in held.Except(next.Values))
            {
                old.Stop?.Cancel();
                if (!old.Work.IsCompleted) leaving.Add(old);
            }
            if (inspected is { } asked) Inspect(asked);
            Publish();
        }
    }

    /// <summary>The account as the settings of one place resolve it: the machine's own entry while both have one home, else one read apart from it.
    /// With a key, one nobody has read yet is read now.</summary>
    public AccountReading Look(string provider, Account account, string? key = null)
    {
        lock (gate)
        {
            var slot = Find(provider, account);
            if (key is not null && !closed && !lifetime.IsCancellationRequested) Inspect(slot, account, key);
            return slot.State;
        }
    }

    /// <summary>The variable that names the account's home, spelled as its settings spell it, with the home: the provider's usual one for an account that
    /// names none.</summary>
    public KeyValuePair<string, string>? Home(string provider, Account account) => Home(account, providers.GetValueOrDefault(provider).Driver?.Accounts);

    /// <summary>What a person calls a site.</summary>
    public string? SiteName(string? site)
    {
        lock (gate) return known?.Others.FirstOrDefault(s => s.Id == site)?.Name ?? site;
    }

    KeyValuePair<string, string>? Home(Account account, AccountAccess? access) => access?.HomeVariable is not { } name ? null
        : ProgramEnvironment.Binding(account.Env, name, host.VariableNames)
            ?? (Usual(account, access) is { } usual ? KeyValuePair.Create(name, usual) : null);

    // A site opens `~` by itself. A program here is given the folder it stands for.
    string? Usual(Account account, AccountAccess access) => account.Site is not null ? access.SiteHome
        : access.SiteHome is ['~', '/', .. var inside] && Person?.Folder is { Length: > 0 } folder ? $"{folder.TrimEnd('/')}/{inside}" : null;

    // As this system compares them, so far as the spelling tells. One it does not see through is only not said to be the person's own.
    static string Plain(string folder) => folder.Replace('\\', '/').TrimEnd('/');
    StringComparison Folders => host.VariableNames.Equals("Path", "PATH") ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    bool Local(Account account, AccountAccess? access, string? home) => access is not null && (access.HomeVariable is null
        || home is not null && Usual(account, access) is { } usual && Plain(home).Equals(Plain(usual), Folders));

    // One sign-in, whatever name or other variables the account has. A site's folders are told apart as Linux does.
    bool Shares(Slot one, Slot other) => one.Provider == other.Provider && one.Definition.Site == other.Definition.Site
        && string.Equals(one.State.Home is { } a ? Plain(a) : null, other.State.Home is { } b ? Plain(b) : null, one.Definition.Site is null ? Folders : StringComparison.Ordinal);

    bool Separate(string home) => Person?.Separate is { Length: > 0 } root && Plain(home).StartsWith(Plain(root) + "/", Folders);

    Slot Open(string provider, Account account, bool elsewhere = false)
    {
        var installed = providers.TryGetValue(provider, out var entry);
        var access = entry.Driver?.Accounts;
        var home = Home(account, access)?.Value;
        var missing = access?.HomeVariable is not null && string.IsNullOrWhiteSpace(home);
        var phase = installed && access is null ? AccountPhase.NoSignIn : AccountPhase.Unchecked;
        // A program that only runs here would sign in here, under a name that says otherwise.
        var misplaced = account.Site is null ? null : access?.SiteHome is null ? AccountProblem.SiteUnsupported
            : home is not null && !home.StartsWith('/') && !home.StartsWith("~/", StringComparison.Ordinal) ? AccountProblem.SiteHome : null;
        return new(provider, account, access, new(account.Name, account.Enabled, new(phase),
            Problem: !installed ? AccountProblem.NoDriver : misplaced ?? (missing ? AccountProblem.NoHome : null), Home: home)
            { CanConnect = access is not null && !missing && misplaced is null, Site = account.Site, Apart = elsewhere, Local = Local(account, access, home) });
    }

    Slot Find(string provider, Account account)
    {
        bool Matches(Slot s) => s.Provider == provider && s.State.Name == account.Name && s.Definition.Site == account.Site &&
            (s.Access is null || (s.Access.HomeVariable is null
                ? s.Definition.Env.SequenceEqual(account.Env) : s.State.Home == Home(account, s.Access)?.Value));
        if (slots.TryGetValue((provider, account.Name), out var primary) && Matches(primary)) return primary;
        if (apart.FirstOrDefault(Matches) is { } found) return found;
        var slot = Open(provider, account, elsewhere: true);
        apart.Add(slot);
        return slot;
    }

    void Publish() => publish([.. providers.Keys.Union(slots.Keys.Select(k => k.Provider)).Select(provider =>
    {
        var (driver, card) = providers.GetValueOrDefault(provider);
        var access = driver?.Accounts;
        return new ProviderReading(provider, access?.HomeVariable,
            [.. slots.Where(p => p.Key.Provider == provider).Select(p => p.Value.State)], access?.ReportsPercent == true)
        {
            Problem = driver is null ? AccountProblem.NoDriver : null, ByCode = access?.ByCode == true, SiteHome = access?.SiteHome,
            Sites = access?.SiteHome is not null && known is { Others.Count: > 0 } ? [new("", known.Here), .. known.Others] : [],
            Variables = [.. card?.LaunchVariables ?? []],
            Catalog = card?.Models is { Length: > 0 } models ? models : null,
            IgnoreCase = host.VariableNames.Equals("Path", "PATH"),
            Homes = access?.HomeVariable is not null && Person?.Separate is { Length: > 0 } root ? $"{Plain(root)}/{Uri.EscapeDataString(provider)}" : null,
        };
    })]);
}
