using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

public sealed partial class AccountBook
{
    readonly HashSet<string> seen = [];
    readonly List<Task> jobs = [];
    Task? ending;
    bool closed => ending is not null;
    // Set once somebody has asked to see the accounts. One configured later is read without being asked again.
    string? inspected;

    void Inspect(string key)
    {
        if (listing.IsCompleted) listing = ListAsync();
        foreach (var slot in slots.Values) Inspect(slot, slot.Definition, key);
    }

    // What an account needs may have been installed since it was missed. Only a person who comes to look has it searched for again: whoever judges a role
    // asks after every answer, and would never stop.
    void Again(string key)
    {
        foreach (var slot in slots.Values.Where(s => s.State.CanConnect && s.Stop is null && AccountProblem.IsAbsent(s.State.Problem)))
            Start(slot, slot.Definition, SignInBy.None, key, asked: true);
    }

    Task listing = Task.CompletedTask;

    // The person can add or remove a site while Daoris runs, so the list is read each time they come to look.
    async Task ListAsync()
    {
        await Task.Yield();
        try
        {
            var found = await host.SitesAsync(lifetime.Token).ConfigureAwait(false);
            lock (gate)
            {
                if (closed || found is null && known is null) return;
                known = found;
                Publish();
            }
        }
        catch (Exception) { }   // the accounts stand without it, and the next look asks again
    }

    void Inspect(Slot slot, Account resolved, string key)
    {
        if (slot.State.CanConnect && slot.State.Report.Phase == AccountPhase.Unchecked && slot.State.Problem is null && slot.Stop is null)
            Start(slot, resolved, SignInBy.None, key, asked: false);
    }

    enum SignInBy { None, Page, Code }

    /// <summary>A press on the accounts, taken once under its key. <paramref name="method"/> `code` signs in by a code. <paramref name="address"/> is what the
    /// page left the person with, handed over under `return`: the address a browser could not open (<see cref="SignInReturn"/>) or the code it showed.
    /// `login` takes the place of a check, and of a sign-in it names.</summary>
    public bool Press(string verb, string key, string? provider, string? name, string? operation, string? method = null, string? address = null)
    {
        lock (gate)
        {
            if (closed || lifetime.IsCancellationRequested) return false;
            if (seen.Contains(key)) return true;
            if (verb == "inspect")
            {
                Again(key);
                Inspect(inspected = key);
                Publish();
                return true;
            }
            if (provider is null || name is null || !slots.TryGetValue((provider, name), out var slot) ||
                !slot.State.CanConnect) return false;
            if (verb is "cancel" or "return")
            {
                if (slot.Stop is null || slot.State.Operation != operation) return false;
                if (verb == "cancel") slot.Stop.Cancel();
                else if (address?.Trim() is not { Length: > 0 } given || slot.State.Prompt is not { } prompt) return false;
                else if (prompt.Pastes && !(prompt.Returns && given.Contains("://", StringComparison.Ordinal)))
                {
                    var whole = !given.Any(char.IsWhiteSpace);
                    if (whole) slot.Process!.Paste(given);
                    slot.State = slot.State with { Prompt = prompt with { Given = whole, Problem = whole ? null : AccountProblem.PasteWrong } };
                }
                else if (prompt.Returns)
                {
                    slot.State = slot.State with { Prompt = prompt with { Problem = null } };
                    jobs.Add(ReturnAsync(slot, slot.Stop, prompt, given));
                }
                else return false;
            }
            else if (verb is "login" or "refresh" && (slot.Stop is null || verb == "login" && Yields(slot.State, operation)))
            {
                if (method == "code" && slot.Access?.ByCode != true) return false;
                slot.Stop?.Cancel();
                Start(slot, slot.Definition, verb == "refresh" ? SignInBy.None : method == "code" ? SignInBy.Code : SignInBy.Page, key, asked: true);
            }
            else return false;
            seen.Add(key);
            Publish();
            return true;
        }
    }

    // A person who adds an account signs in while its first check still runs. A press that knows of no sign-in under way never ends one, and what the
    // provider has taken is only read to its end.
    static bool Yields(AccountReading now, string? operation) => now.Step is null || now.Step != SignInStep.Reading && now.Operation == operation;

    void Start(Slot slot, Account resolved, SignInBy login, string key, bool asked)
    {
        var prior = slot.Before = slot.Stop is null ? slot.State : slot.Before;
        slot.State = prior with { Operation = key, Problem = null, Detail = null, Step = login != SignInBy.None ? SignInStep.Starting : null,
            Report = login != SignInBy.None ? prior.Report with { Phase = AccountPhase.SigningIn } : prior.Report };
        slot.Stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        jobs.RemoveAll(t => t.IsCompletedSuccessfully);
        var before = Task.WhenAll(leaving.Where(old => Shares(old, slot)).Select(old => old.Work).Append(slot.Work));
        jobs.Add(slot.Work = ReadAsync(slot, resolved, prior, login, asked, before, slot.Stop));
    }

    AccountAttempt Attempt(Slot slot, Account resolved, ProgramEnvironment? site, bool statusOnly = false, bool byCode = false, Action? taken = null)
    {
        var (home, env, named) = (slot.State.Home, resolved.Env, false);
        if (home is not null && slot.Access?.HomeVariable is { } name)
        {
            string[] spelled = [.. env.Keys.Where(k => host.VariableNames.Equals(k, name))];
            (env, named) = (env.RemoveRange(spelled).SetItem(name, home), spelled.Length > 0);
        }
        // A folder the person wrote for an account here can be a slip of the pen, so only the usual one and those Daoris named are made.
        return new(host, slot.Provider, env, resolved.Site is null && named && !Separate(home!) ? null : home, site)
        {
            StatusOnly = statusOnly, ByCode = byCode, Taken = taken, Given = slot.Access?.Environment,
        };
    }

    // The sign-in under way sees the address arrive and ends as it would have. Here only what kept it from arriving is told.
    async Task ReturnAsync(Slot slot, CancellationTokenSource stop, SignInPrompt prompt, string given)
    {
        await Task.Yield();
        string? problem = AccountProblem.ReturnWrong;
        if (SignInReturn.Accept(prompt.Link, given) is { } address)
            try
            {
                using var bound = new CancellationTokenSource(TimeSpan.FromMinutes(1), clock);
                using var until = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, bound.Token);
                var site = (await host.SiteAsync(slot.Definition.Site!, false, until.Token).ConfigureAwait(false)).Required();
                problem = await SignInReturn.SendAsync(Attempt(slot, slot.Definition, site), address, until.Token).ConfigureAwait(false) ? null : AccountProblem.ReturnFailed;
            }
            catch (Exception) { problem = AccountProblem.ReturnFailed; }
        lock (gate)
        {
            if (slot.Stop != stop || slot.State.Prompt is not { } shown) return;
            slot.State = slot.State with { Prompt = shown with { Problem = problem } };
            if (!closed) Publish();
        }
    }

    // Who was there last is worth telling as long as it is somebody else: the page may have signed in whoever the browser knew.
    static AccountReading Read(AccountReading prior, AccountReport report) => prior with
    {
        Report = report, Was = (prior.Report.Identity ?? prior.Was) is { } last && last != report.Identity ? last : null,
    };

    async Task ReadAsync(Slot slot, Account resolved, AccountReading prior, SignInBy by, bool asked, Task before, CancellationTokenSource stop)
    {
        await Task.Yield();
        // Two programs over one home would write over each other's sign-in.
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        var login = by != SignInBy.None;
        ProgramEnvironment? site = null;
        HalFault? unread = null;
        // A stopped site takes seconds to start, which is no part of the provider's time. A person who asks may have installed the program since it was read.
        if (resolved.Site is { } at)
            try
            {
                var read = await host.SiteAsync(at, asked, stop.Token).ConfigureAwait(false);
                site = read.Value;
                if (site is null) unread = new(read.Fault ?? Fault.Other, read.Reason);
            }
            catch (Exception failure) { unread = new(Fault.Other, failure.Message); }
        var limit = TimeSpan.FromMinutes(login ? 10 : 1);
        var end = clock.GetUtcNow() + limit;
        using var timeout = new CancellationTokenSource(limit, clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stop.Token);
        void Show(SignInPrompt prompt) => Tell(SignInStep.Waiting,
            prompt with { Returns = site?.LoopbackGet is { Length: > 0 } && SignInReturn.Of(prompt.Link) is not null, Until = end });
        void Tell(SignInStep step, SignInPrompt? prompt = null)
        {
            lock (gate)
            {
                if (until.IsCancellationRequested || slot.Stop != stop) return;
                slot.State = slot.State with { Step = step, Prompt = prompt };
                Publish();
            }
        }
        var process = Attempt(slot, resolved, site, byCode: by == SignInBy.Code, taken: login ? () => Tell(SignInStep.Reading) : null);
        lock (gate) if (slot.Stop == stop) slot.Process = process;
        AccountReport? report = null;
        HalFault? missing = null;
        if (unread is null)
            try
            {
                report = await slot.Access!.Read(process, login, Show, until.Token).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                missing = failure is HalFault { Fault: Fault.NotFound } fault ? fault : null;
                // The provider committed a login but its status reply was interrupted.
                // Recheck just the identity, never repeat the login or the cancelled discovery.
                if (process.Completed && process.Status is null && !lifetime.IsCancellationRequested)
                {
                    using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(15), clock);
                    using var recheck = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, lifetime.Token);
                    var check = Attempt(slot, resolved, site, statusOnly: true);
                    try { process.Identified(await slot.Access!.Read(check, false, Show, recheck.Token).ConfigureAwait(false)); }
                    catch (Exception) { process.Identified(check.Status ?? new(AccountPhase.Unchecked)); }
                }
            }
        lock (gate)
        {
            // Another took its place. That one goes back to what stood before both, or on from it.
            if (slot.Stop != stop)
            {
                stop.Dispose();
                return;
            }
            if (report is not null && (!until.IsCancellationRequested || process.Status is not null))
                slot.State = Read(prior, report) with { ReadAt = clock.GetUtcNow(), Problem = null, Detail = null };
            else if (process.Status is not null || process.Completed)
            {
                var observed = process.Status ?? new(AccountPhase.Unchecked);
                var issue = observed.PhaseAt(clock.GetUtcNow()) is AccountPhase.SignedOut or AccountPhase.Expired ? null :
                    timeout.IsCancellationRequested ? AccountProblem.DiscoveryTimeout :
                    stop.IsCancellationRequested ? AccountProblem.DiscoveryCancelled : AccountProblem.DiscoveryFailed;
                slot.State = Read(prior, observed with { Incomplete = issue }) with { ReadAt = clock.GetUtcNow(), Problem = issue };
            }
            else if (stop.IsCancellationRequested)
                slot.State = login && prior.Report.Phase == AccountPhase.Unchecked && prior.Problem is null
                    ? prior with { Report = new(AccountPhase.SignedOut) } : prior;
            else
            {
                var problem = unread is not null ? unread.Fault == Fault.NotFound ? AccountProblem.NoSite : AccountProblem.SiteUnread : missing is not null ? AccountProblem.NoProgram
                    : timeout.IsCancellationRequested ? login ? AccountProblem.SignInTimeout : AccountProblem.Timeout : by switch
                    {
                        SignInBy.None => AccountProblem.ReadFailed,
                        SignInBy.Code => AccountProblem.CodeFailed,
                        _ => slot.Access?.ByCode == true ? AccountProblem.PageFailed : AccountProblem.Failed,
                    };
                // With nothing to start there, no work can go to it, whatever was read of it before.
                var incomplete = AccountProblem.IsAbsent(problem) ? problem : AccountProblem.IsAbsent(prior.Report.Incomplete) ? null : prior.Report.Incomplete;
                slot.State = prior with
                {
                    Problem = problem, Report = prior.Report with { Incomplete = incomplete }, Detail = unread is { Fault: not Fault.NotFound } ? unread.Message : null,
                };
            }
            slot.Stop = null;
            slot.Process = null;
            stop.Dispose();
            if (!closed) Publish();
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) return new(ending ??= StopAsync());
    }

    async Task StopAsync()
    {
        // The host can outlive this book. Stop discovery and a last identity check as well as the slots.
        using (lifetime)
            await Task.WhenAll(jobs.Append(listing).Append(lifetime.CancelAsync())).ConfigureAwait(false);
    }
}
