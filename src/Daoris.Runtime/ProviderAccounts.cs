using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed record ProviderReading(string Provider, string? HomeVariable, IReadOnlyList<AccountReading> Accounts,
    bool ReportsPercent = false);
public sealed record AccountReading(string Name, bool Enabled, AccountReport Report, string? Operation = null,
    SignInPrompt? Prompt = null, string? Problem = null, DateTimeOffset? ReadAt = null);

/// <summary>One cancellable interaction per configured account. Keep results only for
/// the same provider, name and environment. Never persist an in-flight login.</summary>
public sealed class ProviderAccounts(IEnumerable<IDriver> drivers, ProgramRunner programs, TimeProvider clock, string folder,
    Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) : IAccountCatalog, IAsyncDisposable
{
    sealed class Slot(Account account, AccountAccess? access, Dictionary<string, string> env)
    {
        public AccountAccess? Access => access;
        public Dictionary<string, string> Variables => env;
        public CancellationTokenSource? Stop;
        public AccountReading State = new(account.Name, account.Enabled, new(AccountPhase.Unchecked),
            Problem: access is null ? "accounts.noDriver" :
                string.IsNullOrWhiteSpace(env.GetValueOrDefault(access.HomeVariable)) ? "accounts.noHome" : null);
    }

    readonly Dictionary<string, AccountAccess?> providers = drivers.ToDictionary(d => d.Describe().Provider, d => d.Accounts);
    readonly Lock gate = new();
    readonly HashSet<string> seen = [];
    readonly List<Task> jobs = [];
    Dictionary<(string Provider, string Name), Slot> slots = [];
    bool closed;

    internal void Ended(Message message) => programs.Ended(message);

    public void Configure(SettingsFile? machine)
    {
        lock (gate)
        {
            if (closed) return;
            Dictionary<(string, string), Slot> next = [];
            if (machine is not null)
                foreach (var (provider, accounts) in machine.Accounts)
                foreach (var account in accounts)
                {
                    var key = (provider, account.Name);
                    var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (name, value) in machine.Defaults.Env)
                        if (value is not null) env[name] = value;
                    foreach (var (name, value) in account.Env) env[name] = value;
                    if (slots.TryGetValue(key, out var prior) && prior.State.Enabled == account.Enabled &&
                        prior.Variables.SequenceEqual(env)) next[key] = prior;
                    else next[key] = new(account, providers.GetValueOrDefault(provider), env);
                }
            var retired = slots.Values.Except(next.Values).ToArray();
            slots = next;
            foreach (var old in retired) old.Stop?.Cancel();
            Publish();
        }
    }

    void Publish() => publish([.. providers.Keys.Union(slots.Keys.Select(k => k.Provider)).Select(provider =>
        new ProviderReading(provider, providers.GetValueOrDefault(provider)?.HomeVariable,
            [.. slots.Where(p => p.Key.Provider == provider).Select(p => p.Value.State)],
            providers.GetValueOrDefault(provider)?.ReportsPercent == true))]);

    public string? Unavailable(string provider, string account, string? model)
    {
        lock (gate)
        {
            if (!slots.TryGetValue((provider, account), out var slot) || slot.Access is null) return null;
            var report = slot.State.Report;
            if (report.PhaseAt(clock.GetUtcNow()) is AccountPhase.SignedOut or AccountPhase.SigningIn or AccountPhase.Expired)
                return $"{provider}/{account} needs sign-in";
            return model is not null && report.Models is { } models && !models.Contains(model)
                ? $"{provider}/{account} does not offer {model}" : null;
        }
    }

    public bool Press(string verb, string key, string? provider, string? name, string? operation)
    {
        lock (gate)
        {
            if (closed || closing.IsCancellationRequested) return false;
            if (seen.Contains(key)) return true;
            if (verb == "inspect")
            {
                foreach (var (id, candidate) in slots)
                    if (candidate.State.Report.Phase == AccountPhase.Unchecked && candidate.State.Problem is null && candidate.Stop is null)
                        Start(id.Provider, candidate, false, key);
                Publish();
                return true;
            }
            if (provider is null || name is null || !slots.TryGetValue((provider, name), out var slot) ||
                slot.Access is null || slot.State.Problem == "accounts.noHome") return false;
            if (verb == "cancel")
            {
                if (slot.Stop is null || slot.State.Operation != operation) return false;
                slot.Stop.Cancel();
            }
            else if (verb is "login" or "refresh" && slot.Stop is null)
                Start(provider, slot, verb == "login", key);
            else return false;
            seen.Add(key);
            Publish();
            return true;
        }
    }

    void Start(string provider, Slot slot, bool login, string key)
    {
        var prior = slot.State;
        slot.State = prior with { Operation = key, Problem = null,
            Report = login ? prior.Report with { Phase = AccountPhase.SigningIn } : prior.Report };
        slot.Stop = CancellationTokenSource.CreateLinkedTokenSource(closing);
        jobs.RemoveAll(t => t.IsCompletedSuccessfully);
        jobs.Add(ReadAsync(provider, slot, prior, login, slot.Stop));
    }

    async Task ReadAsync(string provider, Slot slot, AccountReading prior, bool login, CancellationTokenSource stop)
    {
        await Task.Yield();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(login ? 10 : 1), clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stop.Token);
        void Show(SignInPrompt prompt)
        {
            lock (gate)
            {
                if (until.IsCancellationRequested || slot.Stop != stop) return;
                slot.State = slot.State with { Prompt = prompt };
                Publish();
            }
        }
        AccountReading next;
        try
        {
            var process = new AccountProcess(programs, folder, provider, slot.Variables);
            var report = await slot.Access!.Read(process, login, Show, until.Token).ConfigureAwait(false);
            until.Token.ThrowIfCancellationRequested();
            if (report.Phase == AccountPhase.SignedOut && prior.Report.Phase == AccountPhase.SignedIn)
                report = report with { Phase = AccountPhase.Expired };
            next = prior with { Report = report, ReadAt = clock.GetUtcNow(), Problem = null };
        }
        catch (Exception)
        {
            next = prior with { Problem = timeout.IsCancellationRequested ? "accounts.timeout" : login ? "accounts.failed" : "accounts.readFailed" };
        }
        lock (gate)
        {
            slot.State = stop.IsCancellationRequested ? prior with { Problem = null,
                Report = login && prior.Report.Phase == AccountPhase.Unchecked ? new(AccountPhase.SignedOut) : prior.Report } : next;
            slot.Stop = null;
            stop.Dispose();
            if (!closed) Publish();
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            closed = true;
            foreach (var slot in slots.Values) slot.Stop?.Cancel();
        }
        await Task.WhenAll(jobs).ConfigureAwait(false);
    }
}
