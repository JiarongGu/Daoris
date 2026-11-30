using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Work;
using AgentSaid = Daoris.Agents.Said;
using AgentTurnEnded = Daoris.Agents.TurnEnded;
using DeliverySubmitted = Daoris.Delivery.Submitted;
using DeliveryStopped = Daoris.Delivery.Stopped;


namespace Daoris.Lines;

/// <summary>One line: its fact log, its open part and the run it watches. Every decision runs under one gate, so a word, a turn's end and a
/// red are answered one at a time; a fact is written before anyone is told what it records. A failure is a `Waits` with its reason, and the
/// next look retries what it left undone.</summary>
internal sealed class Line(Lines owner, string id, RunId run, CopyLease copy, FactLog<LineFact> log)
{
    const int LastCap = 4_000, FindingsCap = 4_000, TurnBudget = 28_000;
    internal const string NudgeWords = "The run is waiting for a commit of your work on this branch. Commit what you have and end your turn.";
    internal const string PlaceWait = "place";
    internal const string ResetWords = "The limit on your account has lifted. Go on with the work.";
    internal const string RestartWords = "Daoris restarted and your conversation goes on here. Look at the repository, then go on with the work.";
    internal const string AskedOfSupervisor = "The builder ended two turns in a row with no commit while the run waits for one.";

    sealed class Part(int id, Run run, string name)
    {
        public int Id = id;
        public Run Run = run;
        public string Name = name;
        public string Last = "";
        public bool Superseded, Wrote;
        public readonly TaskCompletionSource Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    readonly SemaphoreSlim gate = new(1, 1);
    Part? current;

    LinesOptions Options => owner.Options;
    CancellationToken Life => owner.Life.Token;

    public string Id => id;
    public LineState State => LineState.Of(log.Read().Select(e => (e.At, e.Fact)));
    public IReadOnlyList<LineFact> Facts() => [.. log.Read().Select(e => e.Fact)];

    public void Append(LineFact fact)
    {
        log.Append(fact);
        owner.Changed();
    }

    // ---- parts ----

    public async Task OpenFirstPartAsync(CancellationToken ct)
    {
        try { await OpenPartAsync("start", BriefedPrompt(State), null, Options.Accounts.PickedFor(new LineId(id)), ct); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Append(new Waits("fault:" + e.Message));
            throw;
        }
    }

    /// <summary>What a part with no memory of the line is told first: the standing words and the brief, the brief in a file where it is long.</summary>
    string BriefedPrompt(LineState state) =>
        Brief.Prompt(Brief.Standing(state.Started, Options.Trailer), Brief.Of(state, Options.BriefBound), brief => Spill("brief")(brief));

    static AgentId AgentOf(LineState state) => new(state.Parts.LastOrDefault()?.Agent ?? state.Started.Agent);

    /// <summary>Opens the next part, on the part before it agent unless one is named; the one before has ended (its fact written) by now.</summary>
    async Task OpenPartAsync(string why, string prompt, string? resume, AccountId? account, CancellationToken ct, AgentId? agent = null)
    {
        var state = State;
        agent ??= AgentOf(state);
        var started = await Options.Agents.StartAsync(new StartRequest(agent, account, copy.Path, prompt, null, null, resume, [],
            (_, _) => Task.FromResult(PermissionVerdict.AllowForRun)), ct);
        var part = new Part(state.Parts.Count + 1, started, Options.AccountName(started.Account));
        Append(new PartOpened(part.Id, agent.Value, part.Name, started.Account.Value, started.Conversation, why));
        current = part;
        _ = Task.Run(() => PumpAsync(part));
    }

    /// <summary>The part's end is written once, by whoever ends it first.</summary>
    void WriteEnd(Part part, string how)
    {
        lock (part) { if (part.Wrote) return; part.Wrote = true; }
        Append(new PartEnded(part.Id, how));
    }

    /// <summary>Reads a part's facts: its last message and tier, a turn's end, its end. The starter is the run's single reader.</summary>
    async Task PumpAsync(Part part)
    {
        try
        {
            await foreach (var fact in part.Run.Facts)
                switch (fact)
                {
                    case AgentSaid said: part.Last = said.Text; break;
                    case TierRan tier: Append(new PartTier(part.Id, tier.Ran)); break;
                    case AgentTurnEnded when !part.Superseded:
                        Append(new TurnEnded(part.Id, part.Last.Length <= LastCap ? part.Last : part.Last[..LastCap]));   // first, before anything can fail
                        await Guarded(SettleAsync);
                        break;
                    case Ended ended:
                        if (Life.IsCancellationRequested) break;   // the process is ending: the part is lost as a crash would lose it, and the next start finds it so
                        WriteEnd(part, ended.Kind.ToString());
                        part.Ended.TrySetResult();
                        if (State.Over) break;
                        if (ended.Kind == EndKind.Limit && !part.Superseded)
                        {
                            Append(new Waits(PlaceWait));   // a limit is a turn's end: the part goes on elsewhere, or waits
                            await Guarded(PlaceAsync);
                        }
                        else if (ended.Kind is not (EndKind.Done or EndKind.Cancelled)) Append(new Waits("ended:" + ended.Kind));
                        break;
                }
        }
        catch (Exception e) when (e is not OperationCanceledException) { Append(new Waits("fault:" + e.Message)); }
        finally { part.Ended.TrySetResult(); }
    }

    /// <summary>Deals with the last turn's end: reads the copy's head (a commit beyond the last submitted is the builder's, and goes to
    /// Delivery), then acts on the decision. Only then is the turn settled, so a failure anywhere leaves it to the next look.</summary>
    async Task SettleAsync()
    {
        await gate.WaitAsync(Life);
        try
        {
            var state = State;
            if (state.Over || state.Unsettled is not { } turn) return;
            await SubmitHeadAsync(state);
            await ActAsync(DecideEnd(State));
            Append(new Settled(turn));
        }
        finally { gate.Release(); }
    }

    /// <summary>The copy's head: a commit beyond the last submitted is the builder's, and goes to Delivery.</summary>
    async Task SubmitHeadAsync(LineState state)
    {
        var head = await Options.Copies.HeadOfAsync(copy, Life);
        if (head == (state.Submitted ?? state.Started.Base)) return;
        await Options.Delivery.SubmitAsync(run, head, Life);
        Append(new Submitted(head));
    }

    /// <summary>What a turn's end comes to; accounts are read only where a hand-over waits for it.</summary>
    Decision DecideEnd(LineState state) =>
        Decider.Decide(state, Trigger.TurnEnded, state.HandingTo is { } to ? ReachOf(state, new AgentId(to)) : null);

    /// <summary>What accounts say now, read once for one decision: the part's own, its agent's, the role's other agents', and a named agent's.</summary>
    Reach ReachOf(LineState state, AgentId? named = null)
    {
        var accounts = Options.Accounts;
        var agent = AgentOf(state);
        var own = new AccountId(state.Parts.LastOrDefault()?.AccountId ?? "");
        var others = new[] { Options.Builder }.Concat(Options.Then).Where(a => a != agent).Distinct();
        return new Reach(own, accounts.PickedFor(new LineId(id)), accounts.Of(agent), [.. others.Select(a => new Candidate(a, accounts.Of(a)))],
            named is null ? [] : [.. accounts.Of(named).Where(a => named != agent || a.Id != own)]);
    }

    // ---- words ----

    public Task SayAsync(string words, string by, Level level, CancellationToken ct) => Keep(words, level, by, null, ct);

    /// <summary>The word is kept first; then the decision says whether it goes now, waits for the turn's end or stops the turn.</summary>
    async Task Keep(string words, Level level, string by, string? key, CancellationToken ct)
    {
        Part? stopping;
        await gate.WaitAsync(ct);
        try
        {
            var state = State;
            if (key is not null && state.Words.Any(w => w.Key == key)) return;
            Append(new Said(state.Words.Count + 1, words, level, by, key));
            var decision = Decider.Decide(State, Trigger.WordKept);
            if (decision is not Decision.Interrupt || current is null) { await Guarded(() => ActAsync(decision)); return; }
            stopping = current!;
            stopping.Superseded = true;
        }
        finally { gate.Release(); }

        // The turn is stopped outside the gate, so the stopped part's own last facts never wait on it.
        await stopping.Run.CancelAsync();
        await stopping.Ended.Task.WaitAsync(ct);
        await gate.WaitAsync(ct);
        try
        {
            if (State.Over) return;
            await Guarded(() => TellAsync(text => OpenPartAsync("now", text, stopping.Run.Conversation, stopping.Run.Account, ct)));
        }
        finally { gate.Release(); }
    }

    /// <summary>Acts on a decision, the gate held.</summary>
    async Task ActAsync(Decision decision)
    {
        if (current is null) return;   // after a restart nothing is told to a part until one is open again
        switch (decision)
        {
            case Decision.Move move:
                await MoveAsync(move);
                break;
            case Decision.Nudge:
                Append(new Said(State.Words.Count + 1, NudgeWords, Level.Ordinary, "lines", null));
                await TellAsync(text => current!.Run.SayAsync(text, Life));
                break;
            case Decision.Resume:
                await TellAsync(text => current!.Run.SayAsync(text, Life));
                break;
            case Decision.Ask ask:
                var supervised = await Options.Supervision.AskAsync(ask.Role, new LineId(id), AskedOfSupervisor, Life);
                Append(new Asked(ask.Role, supervised));
                break;
        }
    }

    /// <summary>Says the held words that fit one turn. Each is marked `Sending` before, `Delivered` after saying succeeded; a throw puts them
    /// back to held for the next turn's end.</summary>
    async Task TellAsync(Func<string, Task> send, string? prefix = null)
    {
        var (told, words) = Brief.Told(State.Pending, TurnBudget, Spill("word"));
        if (words.Count == 0 && prefix is null) return;
        var text = prefix is null ? told : words.Count == 0 ? prefix : prefix + "\n\n" + told;
        foreach (var word in words) Append(new Sending(word));
        try { await send(text); }
        catch
        {
            foreach (var word in words) Append(new Unsent(word));
            throw;
        }
        foreach (var word in words) Append(new Delivered(word));
    }

    /// <summary>Writes a text too long for the line to a file in the line's folder and says where.</summary>
    Func<string, string> Spill(string kind) => text =>
    {
        var path = Path.Combine(owner.Folder, $"{id}.{kind}-{Guid.NewGuid().ToString("N")[..8]}.txt");
        File.WriteAllText(path, text);
        return path;
    };

    // ---- moves ----

    /// <summary>The part ended with a limit, or its process is gone: where the line goes next is read from the accounts once and decided once;
    /// when nothing is ready the line waits, and each look asks again, so the wake is the look itself.</summary>
    Task PlaceAsync() => WithGate(PlaceHeldAsync);

    /// <summary>The same, the gate held.</summary>
    async Task PlaceHeldAsync()
    {
        var state = State;
        if (state.Over || state.Open is not null || state.Parts.Count == 0) return;
        if (Decider.Decide(state, Trigger.Place, ReachOf(state)) is Decision.Move move) await MoveAsync(move);
        else if (state.Waits != PlaceWait) Append(new Waits(PlaceWait));
    }

    /// <summary>Opens the part a move says, the gate held. A part still running is ended first; the account the decision judged is the account
    /// opened. Its own account, ready again, goes on in its own conversation told only why; anything else is briefed.</summary>
    async Task MoveAsync(Decision.Move move)
    {
        if (current is { Wrote: false } old)
        {
            await old.Run.FinishAsync();   // the old part ends before the new one opens
            WriteEnd(old, "Done");
        }
        var state = State;
        var last = state.Parts.Last();
        var goesOn = move.Account.Value == last.AccountId && move.Agent.Value == last.Agent && last.Conversation.Length > 0;
        if (goesOn)
            await TellAsync(text => OpenPartAsync(move.Why, text, last.Conversation, move.Account, Life, move.Agent), move.Why == "restart" ? RestartWords : ResetWords);
        else
            await OpenPartAsync(move.Why, BriefedPrompt(state), null, move.Account, Life, move.Agent);
    }

    /// <summary>The next part on the named agent, briefed, in the same copy. A turn that runs finishes first.</summary>
    public Task HandOverAsync(AgentId agent, CancellationToken ct) => WithGate(async () =>
    {
        var state = State;
        if (state.Tip is not null) throw new InvalidOperationException("the quest is closed");
        if (state.Stopped is not null) throw new InvalidOperationException("the line is stopped");
        if (Options.Agents.Known.All(k => k.Id != agent)) throw new InvalidOperationException($"{agent.Value} is not an agent this machine knows");
        if (ReachOf(state, agent).Named.All(a => !a.Ready))
            throw new InvalidOperationException(agent == AgentOf(state) ? $"the line is on {agent.Value} and its account already" : $"no account of {agent.Value} is ready");
        Append(new Handing(agent.Value));
        if (!state.Running && state.Open is not null) await ActAsync(DecideEnd(State));
    }, ct);

    /// <summary>After a restart: what the ended process left of its part is settled and ended (lost), and the line goes on where it can.</summary>
    public Task RecoverAsync() => Guarded(() => WithGate(async () =>
    {
        var state = State;
        if (current is { Wrote: false }) return;   // a process of this host holds the part
        if (state.Open is { } stale)
        {
            if (state.Unsettled is { } turn && state.Stopped is null) { await SubmitHeadAsync(state); Append(new Settled(turn)); }
            Append(new PartEnded(stale.Id, state.Stopped is not null ? "Cancelled" : state.Landing is not null || state.Tip is not null ? "Done" : "Lost"));
            state = State;
            if (!state.Over && state.Landing is null) Append(new Waits(PlaceWait));
        }
        if (State is { Over: false, Landing: null, Waits: PlaceWait, Open: null }) await PlaceHeldAsync();
    }));

    async Task WithGate(Func<Task> act, CancellationToken? ct = null)
    {
        await gate.WaitAsync(ct ?? Life);
        try { await act(); }
        finally { gate.Release(); }
    }

    // ---- the run ----

    /// <summary>Watches the run's facts for the run's own life: a red's findings become an ordinary word, a landing is recorded and closes the
    /// quest, a stop of the run stops the line. A failure in one fact's handling is a wait; nothing ends the loop but the run's end.</summary>
    public void Watch() => _ = Task.Run(async () =>
    {
        string? candidate = null, line = null;
        var seen = 0;
        try
        {
            await foreach (var fact in Options.Delivery.Watch(run, Life))
            {
                seen++;
                try
                {
                    switch (fact)
                    {
                        case Taken taken: line = taken.Line; break;
                        case DeliverySubmitted submitted: candidate = submitted.Candidate.Commit; break;
                        case Answered { Outcome: Outcome.Red } red:
                            var findings = red.Findings ?? "";
                            if (findings.Length > FindingsCap)
                                findings = findings[..FindingsCap] + $"\n[The rest of the findings is in the file {Spill("red")(red.Findings!)}]";
                            await Keep($"{red.Requirement} is red: {findings}", Level.Ordinary, "delivery", $"answered:{seen}", Life);
                            break;
                        case Landed landed:
                            if (State.Landing is null) Append(new LandedOn(landed.Witness, line!, candidate ?? State.Submitted!));
                            await LandedAsync();
                            break;
                        case DeliveryStopped stopped when !State.Over: await StopAsync(stopped.Reason, Life); break;
                        case Returned: return;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException) { Append(new Waits("fault:" + e.Message)); }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { Append(new Waits("fault:" + e.Message)); }
    });

    /// <summary>Closes the quest on the landed tip, bound to it by Copies' proof; then lets the builder's part go.</summary>
    async Task LandedAsync()
    {
        Part? part;
        await gate.WaitAsync(Life);
        try
        {
            var state = State;
            if (state.Tip is not null || state.Landing is not { } landing) return;
            var proof = await Options.Copies.IsOnAsync(new RepoId(state.Started.Repo), landing.Candidate, landing.Line, Life);
            var quest = new QuestId(state.Started.Quest);
            await Options.Work.CloseAsync(quest, new Closing.Done(new BoundWitness(quest, landing.Line, landing.Tip, proof.Answer)), Life);
            Append(new Closed(landing.Tip));
            part = current;
        }
        finally { gate.Release(); }
        if (part is { Ended.Task.IsCompleted: false }) await part.Run.FinishAsync();
    }

    /// <summary>Stops the part and the run (which returns its copy), then declines the quest with the reason.</summary>
    public async Task StopAsync(string reason, CancellationToken ct)
    {
        Part? part;
        await gate.WaitAsync(ct);
        try
        {
            var state = State;
            if (state.Stopped is not null || state.Tip is not null) return;
            Append(new Stopped(reason));
            part = current;
        }
        finally { gate.Release(); }
        if (part is { Ended.Task.IsCompleted: false }) await part.Run.CancelAsync();
        await ReleaseAsync(ct);
    }

    async Task ReleaseAsync(CancellationToken ct)
    {
        var state = State;
        if (state.Stopped is not { } reason || state.Released) return;
        await Options.Delivery.StopAsync(run, reason, ct);
        await Options.Work.CloseAsync(new QuestId(state.Started.Quest), new Closing.Declined(string.IsNullOrWhiteSpace(reason) ? "stopped" : reason), ct);
        Append(new Released());
    }

    /// <summary>The look: finishes what a failure left undone.</summary>
    public Task LookAsync(CancellationToken ct) => Guarded(async () =>
    {
        var state = State;
        if (state.Stopped is not null) await ReleaseAsync(ct);
        else if (state.Landing is not null && state.Tip is null) await LandedAsync();
        else if (state.Over) return;
        else if (state.Open is not null && current is null || state.Waits == PlaceWait) await RecoverAsync();   // a restart's part, or a wait for an account: ask again
        else if (state.Unsettled is not null) await SettleAsync();
    });

    /// <summary>A line found on disk: its run is watched again and a part this host did not start is dealt with.</summary>
    public void Resume()
    {
        if (!State.Over) Watch();
        _ = RecoverAsync();
    }

    /// <summary>Lets go of the part still open, as the end of the process would.</summary>
    public void Release()
    {
        if (current is { Ended.Task.IsCompleted: false } part) part.Run.CancelAsync().Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>A failure the line cannot mend now is a fact the owner sees as a wait, never an exception into a pump.</summary>
    async Task Guarded(Func<Task> act)
    {
        try { await act(); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Append(new Waits("fault:" + e.Message));
        }
    }
}
