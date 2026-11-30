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
/// red are answered one at a time; a fact is written before anyone is told what it records.</summary>
internal sealed class Line(Lines owner, string id, RunId run, CopyLease copy, FactLog<LineFact> log)
{
    const int LastCap = 4_000;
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
                    case AgentTurnEnded when !part.Superseded: await Guarded(() => TurnEndedAsync(part)); break;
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

    /// <summary>Reads the copy's head: a commit beyond the last submitted is the builder's, and goes to Delivery. Then the decision.</summary>
    async Task TurnEndedAsync(Part part)
    {
        await gate.WaitAsync(Life);
        try
        {
            var state = State;
            if (state.Over || part.Superseded) return;
            var head = await Options.Copies.HeadOfAsync(copy, Life);
            var committed = head != (state.Submitted ?? state.Started.Base);
            if (committed)
            {
                await Options.Delivery.SubmitAsync(run, head, Life);
                Append(new Submitted(head));
            }
            var waitsOnBuild = !committed && Options.Delivery.Judge(run).Step == Step.Build;
            Append(new TurnEnded(part.Id, committed, waitsOnBuild, part.Last.Length <= LastCap ? part.Last : part.Last[..LastCap]));
            await ActAsync(Decider.Decide(State, Trigger.TurnEnded));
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
            var text = Told();
            await Guarded(() => OpenPartAsync("now", text, stopping.Run.Conversation, stopping.Run.Account, ct));
        }
        finally { gate.Release(); }
    }

    /// <summary>Acts on a decision, the gate held. A word is settled (Delivered) before it is said, so it is never said twice.</summary>
    async Task ActAsync(Decision decision)
    {
        switch (decision)
        {
            case Decision.Nudge:
                Append(new Said(State.Words.Count + 1, NudgeWords, Level.Ordinary, "lines", null));
                await current!.Run.SayAsync(Told(), Life);
                break;
            case Decision.Resume:
                await current!.Run.SayAsync(Told(), Life);
                break;
            case Decision.Ask ask:
                var asked = await Options.Supervision.AskAsync(ask.Role, new LineId(id), AskedOfSupervisor, Life);
                Append(new Waits(asked ? "supervisor" : "nobody"));
                break;
        }
    }

    /// <summary>Settles every word still waiting and returns what the part is told. The owner's and Daoris's own words go as written; another's
    /// is a claim, said as one.</summary>
    string Told()
    {
        var pending = State.Pending;
        foreach (var word in pending) Append(new Delivered(word.Id));
        return string.Join("\n\n", pending.Select(w => w.By is LinesOptions.Owner or "lines" or "delivery" ? w.Words : $"{w.By} says: {w.Words}"));
    }

    // ---- the run ----

    /// <summary>Watches the run's facts for the line's life: a red's findings become an ordinary word, a landing closes the quest, a stop of the
    /// run stops the line.</summary>
    public void Watch() => _ = Task.Run(async () =>
    {
        string? candidate = null, line = null;
        var seen = 0;
        try
        {
            await foreach (var fact in Options.Delivery.Watch(run, Life))
            {
                seen++;
                switch (fact)
                {
                    case Taken taken: line = taken.Line; break;
                    case DeliverySubmitted submitted: candidate = submitted.Candidate.Commit; break;
                    case Answered { Outcome: Outcome.Red } red:
                        await Keep($"{red.Requirement} is red: {red.Findings}", Level.Ordinary, "delivery", $"answered:{seen}", Life);
                        break;
                    case Landed landed: await LandedAsync(landed.Witness, line!, candidate); break;
                    case DeliveryStopped stopped when !State.Over: await StopAsync(stopped.Reason, Life); break;
                    case Returned: return;
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { Append(new Waits("fault:" + e.Message)); }
    });

    /// <summary>Closes the quest on the landed tip, bound to it by Copies' proof; then lets the builder's part go.</summary>
    async Task LandedAsync(string tip, string line, string? candidate)
    {
        Part? part;
        await gate.WaitAsync(Life);
        try
        {
            var state = State;
            if (state.Over) return;
            var proof = await Options.Copies.IsOnAsync(new RepoId(state.Started.Repo), candidate ?? state.Submitted!, line, Life);
            var quest = new QuestId(state.Started.Quest);
            await Options.Work.CloseAsync(quest, new Closing.Done(new BoundWitness(quest, line, tip, proof.Answer)), Life);
            Append(new Closed(tip));
            part = current;
        }
        catch (WorkRefusedException e) { Append(new Waits("fault:" + e.Message)); return; }
        finally { gate.Release(); }
        if (part is { Ended.Task.IsCompleted: false }) await part.Run.FinishAsync();
    }

    public async Task StopAsync(string reason, CancellationToken ct)
    {
        Part? part;
        await gate.WaitAsync(ct);
        try
        {
            if (State.Over) return;
            Append(new Stopped(reason));
            part = current;
        }
        finally { gate.Release(); }
        if (part is { Ended.Task.IsCompleted: false }) await part.Run.CancelAsync();
        await Options.Delivery.StopAsync(run, reason, ct);
    }

    /// <summary>Lets go of the part still open, as the end of the process would.</summary>
    public void Release()
    {
        if (current is { Ended.Task.IsCompleted: false } part) part.Run.CancelAsync().Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>A failure the line cannot mend is a fact the owner sees as a wait, never an exception into a pump.</summary>
    async Task Guarded(Func<Task> act)
    {
        try { await act(); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Append(new Waits("fault:" + e.Message));
        }
    }
}
