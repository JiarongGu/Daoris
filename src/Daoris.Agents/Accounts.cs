using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>An account as judged now. Windows are those that hold now (the judge's one rule): one past its reset is not among them but in Lapsed, free since its reset. ReadAt is when its usage was last read.</summary>
public sealed record AccountView(AccountId Id, AgentId Agent, string? Label, int Number, DateTimeOffset Added, bool On, bool AllowExtra, AccountState State,
    DateTimeOffset? RetryAt, string? Note, IReadOnlyList<WindowFact> Windows, double Used, DateTimeOffset? LimitedUntil, string? Plan = null, DateTimeOffset? SignedInAt = null, string? Provider = null, bool SignedIn = false, bool Machine = false,
    IReadOnlyList<WindowFact>? Lapsed = null, DateTimeOffset? ReadAt = null, AccountBalances? Balances = null)
{
    /// <summary>What names the account in the window and outside it: its agent's display name and number ("Claude Code 1", "Codex 1"), never who it is signed in as and never the owner's label.</summary>
    public string Tag => $"{AgentAdapter.For(new AgentId(Provider ?? Agent.Value))?.DisplayName ?? Provider ?? Agent.Value} {Number}";

    /// <summary>The command form of the tag, which a console or an assistant may still type ("claude-code #1").</summary>
    public string CommandTag => $"{Provider ?? Agent.Value} #{Number}";
}

/// <summary>A start with no account of its agent ready: the window says it in its own words (the agent's name is the one thing it needs), never by this message.</summary>
public sealed class NoAccountReady(AgentId agent) : InvalidOperationException($"no account of {agent.Value} is ready to start")
{
    public AgentId Agent { get; } = agent;
}

/// <summary>The wait after a failed start or read: one minute, doubling to sixteen, for the account and the fleet alike.</summary>
internal static class Backoff
{
    static readonly TimeSpan[] Steps = [.. new[] { 1, 2, 4, 8, 16 }.Select(m => TimeSpan.FromMinutes(m))];
    public static TimeSpan After(int fails) => Steps[Math.Min(fails, Steps.Length - 1)];
}

/// <summary>`Issued` is the highest number each kind has handed out, so a number a removed account held is never given again.</summary>
internal sealed record AccountsFile(IReadOnlyList<AccountFact> Accounts, IReadOnlyDictionary<string, int>? Issued = null);

/// <summary>The owner's accounts, as latest facts in one file. Nothing is kept as history and no state is stored: the state of an
/// account is read from its facts at the time asked. Five things change facts: a switch, a limit message, a readout, a start's
/// result and the clock.</summary>
public sealed class Accounts
{
    const string FileName = "accounts", ConversationsFileName = "conversations";

    readonly FileStore store;
    readonly TimeProvider clock;

    /// <summary>`profile` is where the machine's own sign-ins are kept (the user's profile folder when none is given); `protection` seals the keys accounts are given
    /// (<see cref="Secrets"/>), and with none no key is kept.</summary>
    public Accounts(FileStore store, TimeProvider clock, string? profile = null, IProtection? protection = null)
        : this(store, clock, profile is null ? AgentAdapter.Shipped : AgentAdapter.ShippedIn(profile), protection) { }

    internal Accounts(FileStore store, TimeProvider clock, IReadOnlyList<AgentAdapter> adapters, IProtection? protection = null)
    {
        this.store = store;
        this.clock = clock;
        Adapters = adapters;
        Secrets = new SecretStore(new FileStore(Path.Combine(store.Folder, "sealed")), protection);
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

    /// <summary>Where the agent keeps the machine's own sign-in, for an account that uses it; null for a kind that keeps none.</summary>
    public string? MachineHomeOf(AgentId agent) => (Adapter(agent) ?? throw new ArgumentException($"unknown agent '{agent.Value}'; known: {Names()}", nameof(agent))).MachineHome;

    /// <summary>Adds an account of an agent in a folder it owns, which no other account holds: two accounts on one folder are one sign-in and one
    /// quota counted twice. It is on and not yet known to be signed in, and has no name: its key is an id.</summary>
    public AccountId Add(AgentId agent, string folder)
    {
        var adapter = Adapter(agent) ?? throw new ArgumentException($"unknown agent '{agent.Value}'; known: {Names()}", nameof(agent));
        var full = Path.GetFullPath(folder);
        var id = $"acct-{Guid.NewGuid().ToString("N")[..8]}";
        Change((list, issued) =>   // the folder is looked at under the lock the add is written under, so two adds at once on one folder make one account
        {
            if (list.FirstOrDefault(a => string.Equals(Path.GetFullPath(a.Folder), full, StringComparison.OrdinalIgnoreCase)) is { } holder)
                throw new ArgumentException($"account {holder.Id} ({AdapterOf(holder).Id.Value} #{holder.Number}) already keeps its sign-in in that folder");
            var number = Math.Max(list.Where(a => a.Agent == adapter.AccountKey).Select(a => a.Number).DefaultIfEmpty().Max(), issued.GetValueOrDefault(adapter.AccountKey)) + 1;
            issued[adapter.AccountKey] = number;
            list.Add(new AccountFact(id, adapter.AccountKey, null, number, folder, clock.GetUtcNow(), On: true, SignedIn: false, AllowExtra: false,
            FailCount: 0, RetryAt: null, Note: null));
        });
        return new AccountId(id);
    }

    const string CheckedFileName = "checked-models";

    /// <summary>Daoris's own store of the keys accounts were given, beside the accounts' records and under no account's home: no folder an agent is handed holds a key.</summary>
    internal SecretStore Secrets { get; }

    /// <summary>Keeps the key the owner gave an account of a kind signed in by a key (a second gift replaces the first), sealed in <see cref="Secrets"/>, and the model it is
    /// checked against among the accounts' records (none named keeps the one it was checked against). No home, record, row, log or fact holds the key; it reaches the agent only as the kind's driver hands it (Gemini's: in
    /// ACP `authenticate`), and <see cref="Remove"/> deletes it.</summary>
    public void GiveKey(AccountId account, string key, string? model = null)
    {
        var fact = Fact(account);
        if (!AdapterOf(fact).TakesKey) throw new ArgumentException($"{AdapterOf(fact).Id.Value} is not signed in by a key it holds itself");
        Secrets.Put(account.Value, key.Trim());
        if (model is not null) Checked(models => models[account.Value] = model);
    }

    /// <summary>The key the owner gave an account of a kind signed in by a key; null where none was given.</summary>
    internal string? Key(AccountId account) => List().Any(a => a.Id == account) ? Secrets.Get(account.Value) : null;

    /// <summary>The model the account's key is checked against; null where none was given.</summary>
    internal string? CheckedModel(AccountId account) => store.Read<Dictionary<string, string>>(CheckedFileName)?.GetValueOrDefault(account.Value);

    void Checked(Action<Dictionary<string, string>> change)
    {
        using var _ = store.Lock(CheckedFileName, LockWait);
        var models = store.Read<Dictionary<string, string>>(CheckedFileName) ?? [];
        change(models);
        store.Write(CheckedFileName, models);
    }

    /// <summary>Removes an account: its record, and the folder that holds Daoris's copy of its sign-in. An account that uses the agent's own sign-in on this machine (its folder is the agent's) loses
    /// its record only, never that folder. A folder that cannot be deleted (an agent still holds it) leaves the account listed, though part of its sign-in may already be gone. Its number is never given again. An account not known throws <see cref="KeyNotFoundException"/>.</summary>
    public void Remove(AccountId account) =>
        Change((list, _) =>
        {
            var at = list.FindIndex(a => a.Id == account.Value);
            if (at < 0) throw new KeyNotFoundException($"no account '{account.Value}'");
            if (!IsMachine(list[at]) && Directory.Exists(list[at].Folder))
            {
                try { Directory.Delete(list[at].Folder, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidOperationException($"the sign-in folder of {AdapterOf(list[at]).Id.Value} #{list[at].Number} could not be deleted, so the account stays, though part of its sign-in may be gone: {e.Message}"); }
            }
            list.RemoveAt(at);
            Secrets.Remove(account.Value);   // its key, where it was given one, leaves with it
            Checked(models => models.Remove(account.Value));
        });

    // The agent's own folder (the machine's sign-in), or one that holds it, or a drive's root: never Daoris's to delete.
    internal bool IsMachine(AccountFact a)
    {
        static string Bare(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Bare(a.Folder);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) == full
            || Adapters.Select(x => x.MachineHome).OfType<string>().Any(m => Bare(m) is var own && (own.Equals(full, comparison) || own.StartsWith(full + Path.DirectorySeparatorChar, comparison)));
    }

    /// <summary>The account by its id, its tag ("Claude Code 1") or the command form of it ("claude-code #1"); null for none.</summary>
    public AccountView? Find(string idOrTag) => List().FirstOrDefault(a => a.Id.Value == idOrTag || string.Equals(a.Tag, idOrTag, StringComparison.OrdinalIgnoreCase) || string.Equals(a.CommandTag, idOrTag, StringComparison.OrdinalIgnoreCase));

    /// <summary>Sets the label the owner gives an account; empty clears it, and the window then shows who it is signed in as.</summary>
    public void Rename(AccountId account, string? label) => Update(account, a => a with { Label = Cleaned(label) is { Length: > 0 } clean ? clean : null });

    public const int LabelMax = 60;

    /// <summary>A label as it is kept: no control, format (bidi, zero-width) or line characters, trimmed, at most <see cref="LabelMax"/> long.</summary>
    internal static string Cleaned(string? label)
    {
        var kept = new string([.. (label ?? "").Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) is not (System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator))]).Trim();
        return kept.Length > LabelMax ? kept[..LabelMax].TrimEnd() : kept;
    }

    public IReadOnlyList<AccountView> List()
    {
        var now = clock.GetUtcNow();
        return [.. Load().Select(a => View(a, now))];
    }

    AccountView View(AccountFact a, DateTimeOffset now) => new(new AccountId(a.Id), new AgentId(a.Agent), a.Label, a.Number, a.Added, a.On, a.AllowExtra,
        AccountJudge.State(a, now), a.RetryAt, a.Note, [.. AccountJudge.Live(a, now)], AccountJudge.UsedShare(a, now), AccountJudge.LimitedUntil(a, now),
        a.Usage?.Plan, a.SignedInAt, Adapters.FirstOrDefault(x => x.AccountKey == a.Agent)?.Id.Value, a.SignedIn, IsMachine(a),
        [.. AccountJudge.Lapsed(a, now)], AccountJudge.ReadAt(a), a.Usage?.Balances);

    // Who a probe said an account is signed in as (Codex keeps no profile, only its credential): in memory alone, for the card, gone with the process.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, AccountIdentity> told = new();

    internal void Told(AccountId account, AccountIdentity? who) { if (who is null) told.TryRemove(account.Value, out _); else told[account.Value] = who; }

    /// <summary>Each account as judged now with who its agent's profile says, or its probe said (Codex), a signed-in one is signed in as (read from its home, never its credential); for the
    /// account rows alone, so no other reader of the accounts holds it.</summary>
    internal IReadOnlyList<(AccountView View, AccountIdentity? Who)> Shown()
    {
        var now = clock.GetUtcNow();
        return [.. Load().Select(a => (View(a, now), a.SignedIn ? Adapters.FirstOrDefault(x => x.AccountKey == a.Agent)?.Identity(a.Folder) ?? told.GetValueOrDefault(a.Id) : null))];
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
        return AccountJudge.Choose(Load(), adapter.AccountKey, family, clock.GetUtcNow()) is { } chosen ? new AccountId(chosen.Id) : null;
    }

    /// <summary>Off tears nothing down. On clears the stored wait and failures, so the account is choosable at once.</summary>
    public void Switch(AccountId account, bool on) => Update(account, a => on ? a with { On = true, FailCount = 0, RetryAt = null } : a with { On = false });

    public void AllowExtra(AccountId account, bool allowed) => Update(account, a => a with { AllowExtra = allowed });

    public void Record(AccountId account, RunFact fact)
    {
        if (fact is SignedOut or SignedIn or Ended { Kind: EndKind.Access }) told.TryRemove(account.Value, out _);   // a changed sign-in is not who it was
        Update(account, a => Apply(a, fact));
    }

    /// <summary>Whether recording the fact changes the account (the facts <see cref="Apply"/> reads; any other leaves it as it was).</summary>
    internal static bool Changes(RunFact fact) => fact is Limited or SignedOut or SignedIn or Used or Ended;

    static AccountFact Apply(AccountFact a, RunFact fact) => fact switch
    {
        Limited l => a with
        {
            Note = l.Raw,
            Usage = WithLimit(a.Usage, l),
        },
        SignedOut s => a with { SignedIn = false, Note = s.Raw },
        SignedIn s => a with { SignedIn = true, Note = null, SignedInAt = s.At },
        Used u => a with { Usage = WithReading(a.Usage, u) },
        Ended { Kind: EndKind.Done or EndKind.Cancelled } => a with { SignedIn = true, FailCount = 0, RetryAt = null },   // a run that opened and that no failure ended: a cancel is a session's normal end
        Ended { Kind: EndKind.Access } e => a with { SignedIn = false, Note = e.Raw },
        Ended { Kind: EndKind.Transient or EndKind.Fatal } e => a with
        {
            FailCount = a.FailCount + 1,
            RetryAt = e.At + Backoff.After(a.FailCount),
            Note = e.Raw,
        },
        _ => a,
    };

    static AccountUsage WithLimit(AccountUsage? previous, Limited limit)
    {
        var usage = previous ?? new AccountUsage([]);
        var window = new WindowUse(null, 1, limit.ResetsAt ?? ResetClause.LiftsAt(null, limit.At),
            Bucket: limit.Family is { } family ? new UsageBucket(family) : null);
        return usage with { Windows = With(usage.Windows, new WindowFact(window, limit.At, null)) };
    }

    static AccountUsage WithReading(AccountUsage? previous, Used read)
    {
        var usage = previous ?? new AccountUsage([]);
        return usage with
        {
            Windows = read.Windows.Aggregate(usage.Windows, (windows, w) => With(windows, new WindowFact(w, read.At, read.Source))),
            Plan = read.Plan ?? usage.Plan,
            SpendCapped = read.SpendCapped,
            Balances = read.Extra is not null || read.Prepaid is not null ? new AccountBalances(read.At, read.Source, read.Extra, read.Prepaid) : null,   // balances belong to the reading that carried them
        };
    }

    static IReadOnlyList<WindowFact> With(IReadOnlyList<WindowFact> windows, WindowFact window) =>
        [.. windows.Where(w => w.Window.Key != window.Window.Key || (w.Source is null) != (window.Source is null)), window];

    string Names() => string.Join(", ", Adapters.Select(a => a.Id.Value));

    // A read meets no write half done: a reader that met the file mid-replace would see no accounts at all.
    List<AccountFact> Load()
    {
        using var _ = store.Lock(FileName, LockWait);
        return Read().Accounts;
    }

    // A record of a kind no adapter serves (one an earlier build wrote) is absent: never listed, never offered a sign-in, dropped by the next write.
    (List<AccountFact> Accounts, Dictionary<string, int> Issued) Read() =>
        store.Read<AccountsFile>(FileName) is { } file ? ([.. file.Accounts.Where(a => Adapters.Any(x => x.AccountKey == a.Agent))], new(file.Issued ?? new Dictionary<string, int>())) : ([], []);

    void Update(AccountId account, Func<AccountFact, AccountFact> change) =>
        Change(list =>
        {
            var at = list.FindIndex(a => a.Id == account.Value);
            if (at < 0) throw new KeyNotFoundException($"no account '{account.Value}'");
            list[at] = change(list[at]);
        });

    void Change(Action<List<AccountFact>> change) => Change((list, _) => change(list));

    void Change(Action<List<AccountFact>, Dictionary<string, int>> change)
    {
        using (store.Lock(FileName, LockWait))
        {
            var (list, issued) = Read();
            change(list, issued);
            store.Write(FileName, new AccountsFile(list, issued));
        }
        Changed?.Invoke();
    }

    /// <summary>Raised after every write, for the rows that show these accounts and the lines that wait on one.</summary>
    public event Action? Changed;
}
