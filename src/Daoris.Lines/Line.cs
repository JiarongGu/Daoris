using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Work;
using AgentSaid = Daoris.Agents.Said;
using AgentTurnEnded = Daoris.Agents.TurnEnded;
using DeliverySubmitted = Daoris.Delivery.Submitted;
using DeliveryStopped = Daoris.Delivery.Stopped;
using Outcome = Daoris.Delivery.Outcome;

namespace Daoris.Lines;

/// <summary>One line: its fact log, its open part and the run it watches. Every decision runs under one gate, so a word, a turn's end and a
/// red are answered one at a time; a fact is written before anyone is told what it records. A failure is a `Waits` with its reason, and the
/// next look retries what it left undone.</summary>
internal sealed class Line(Lines owner, string id, RunId run, CopyLease copy, FactLog<LineFact> log)
{
    const int LastCap = 4_000, FindingsCap = 4_000, TurnBudget = 28_000;
    internal const string NudgeWords = "The run is waiting for a commit of your work on this branch. Commit what you have and end your turn.";
    internal const string AskedOfSupervisor = "The builder ended two turns in a row with no commit while the run waits for one.";

    sealed class Part(int id, Run run, string name)
    {
        public int Id = id;
        public Run Run = run;
        public string Name = name;
        public string Last = "";
        public bool Superseded;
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

    public async Task OpenFirstPartAsync(string briefFile, CancellationToken ct)
    {
        var state = State;
        var prompt = Brief.Prompt(Brief.Standing(state.Started, Options.Trailer), Brief.Of(state, Options.BriefBound), brief =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(briefFile)!);
            File.WriteAllText(briefFile, brief);
            return briefFile;
        });
        try { await OpenPartAsync("start", prompt, null, null, ct); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Append(new Waits("fault:" + e.Message));
            throw;
        }
    }

    /// <summary>Opens the next part; the one before has ended (its fact written) by now.</summary>
    async Task OpenPartAsync(string why, string prompt, string? resume, AccountId? account, CancellationToken ct)
    {
        var state = State;
        var agent = new AgentId(state.Started.Agent);
        var started = await Options.Agents.StartAsync(new StartRequest(agent, account, copy.Path, prompt, null, null, resume, [],
            (_, _) => Task.FromResult(PermissionVerdict.AllowForRun)), ct);
        var part = new Part(state.Parts.Count + 1, started, Options.AccountName(started.Account));
        Append(new PartOpened(part.Id, agent.Value, part.Name, started.Conversation, why));
        current = part;
        _ = Task.Run(() => PumpAsync(part));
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
                        Append(new PartEnded(part.Id, ended.Kind.ToString()));
                        if (ended.Kind is not (EndKind.Done or EndKind.Cancelled) && !State.Over) Append(new Waits("ended:" + ended.Kind));
                        part.Ended.TrySetResult();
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
            var head = await Options.Copies.HeadOfAsync(copy, Life);
            if (head != (state.Submitted ?? state.Started.Base))
            {
                await Options.Delivery.SubmitAsync(run, head, Life);
                Append(new Submitted(head));
            }
            await ActAsync(Decider.Decide(State, Trigger.TurnEnded));
            Append(new Settled(turn));
        }
        finally { gate.Release(); }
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
            if (decision is not Decision.Interrupt) { await Guarded(() => ActAsync(decision)); return; }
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
        switch (decision)
        {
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
    async Task TellAsync(Func<string, Task> send)
    {
        var (text, words) = Brief.Told(State.Pending, TurnBudget, Spill("word"));
        if (words.Count == 0) return;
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
        else if (state.Unsettled is not null) await SettleAsync();
    });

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
