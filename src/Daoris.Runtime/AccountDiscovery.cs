using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class ProviderAccounts
{
    readonly HashSet<string> seen = [];
    readonly List<Task> jobs = [];
    bool closed;

    internal void Ended(Message message) => programs.Ended(message);

    void Inspect(Slot slot, Account resolved, string key)
    {
        if (slot.State.Report.Phase == AccountPhase.Unchecked && slot.State.Problem is null && slot.Stop is null)
            Start(slot, resolved, false, key);
    }

    public bool Press(string verb, string key, string? provider, string? name, string? operation)
    {
        lock (gate)
        {
            if (closed || closing.IsCancellationRequested) return false;
            if (seen.Contains(key)) return true;
            if (verb == "inspect")
            {
                foreach (var candidate in slots.Values) Inspect(candidate, candidate.Definition, key);
                Publish();
                return true;
            }
            if (provider is null || name is null || !slots.TryGetValue((provider, name), out var slot) ||
                !slot.State.CanConnect) return false;
            if (verb == "cancel")
            {
                if (slot.Stop is null || slot.State.Operation != operation) return false;
                slot.Stop.Cancel();
            }
            else if (verb is "login" or "refresh" && slot.Stop is null)
                Start(slot, slot.Definition, verb == "login", key);
            else return false;
            seen.Add(key);
            Publish();
            return true;
        }
    }

    void Start(Slot slot, Account resolved, bool login, string key)
    {
        var prior = slot.State;
        slot.State = prior with { Operation = key, Problem = null,
            Report = login ? prior.Report with { Phase = AccountPhase.SigningIn } : prior.Report };
        slot.Stop = CancellationTokenSource.CreateLinkedTokenSource(closing);
        jobs.RemoveAll(t => t.IsCompletedSuccessfully);
        jobs.Add(ReadAsync(slot, resolved, prior, login, slot.Stop));
    }

    async Task ReadAsync(Slot slot, Account resolved, AccountReading prior, bool login, CancellationTokenSource stop)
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
        var process = new AccountProcess(programs, folder, slot.Provider, resolved.Env);
        AccountReport? report = null;
        try
        {
            report = await slot.Access!.Read(process, login, Show, until.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The provider committed a login but its status reply was interrupted.
            // Recheck just the identity, never repeat the login or the cancelled discovery.
            if (process.Completed && process.Status is null && !closing.IsCancellationRequested)
            {
                using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(15), clock);
                using var recheck = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, closing);
                var check = new AccountProcess(programs, folder, slot.Provider, resolved.Env) { StatusOnly = true };
                try { process.Identified(await slot.Access!.Read(check, false, Show, recheck.Token).ConfigureAwait(false)); }
                catch (Exception) { process.Identified(check.Status ?? new(AccountPhase.Unchecked)); }
            }
        }
        lock (gate)
        {
            if (report is not null && (!until.IsCancellationRequested || process.Status is not null))
                slot.State = prior with { Report = report, ReadAt = clock.GetUtcNow(), Problem = null };
            else if (process.Status is not null || process.Completed)
            {
                var observed = process.Status ?? new(AccountPhase.Unchecked);
                var issue = observed.PhaseAt(clock.GetUtcNow()) is AccountPhase.SignedOut or AccountPhase.Expired ? null :
                    timeout.IsCancellationRequested ? "accounts.discoveryTimeout" :
                    stop.IsCancellationRequested ? "accounts.discoveryCancelled" : "accounts.discoveryFailed";
                slot.State = prior with { Report = observed with { Incomplete = issue }, ReadAt = clock.GetUtcNow(), Problem = issue };
            }
            else if (stop.IsCancellationRequested)
                slot.State = login && prior.Report.Phase == AccountPhase.Unchecked && prior.Problem is null
                    ? prior with { Report = new(AccountPhase.SignedOut) } : prior;
            else slot.State = prior with { Problem = timeout.IsCancellationRequested ? "accounts.timeout" : login ? "accounts.failed" : "accounts.readFailed" };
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
            foreach (var slot in slots.Values.Concat(scoped)) slot.Stop?.Cancel();
        }
        await Task.WhenAll(jobs).ConfigureAwait(false);
    }
}
