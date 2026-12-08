using Daoris.Drivers;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Work;
using DeliverySubmitted = Daoris.Delivery.Submitted;
using DeliveryStopped = Daoris.Delivery.Stopped;

namespace Daoris.Sessions;

/// <summary>The delivery half of a builder's line, held by its <see cref="Session"/>: the copy the builder works in (taken again after a restart, returned at the line's exit), the head it submits
/// to Delivery, and the tools that act on that copy. The conversation (parts, words, moves) stays in the line, which calls in here and is called back through its internal members.</summary>
internal sealed class SessionDelivery(Session line, SessionManager lines, string id, CopyLease copy)
{
    SessionId Key => new(id);
    SessionManagerOptions Options => line.Options;
    CancellationToken Life => line.Life;
    const int FindingsCap = 4_000;
    internal string CopyPath => copy.Path;

    /// <summary>The tools of a builder that deliver: `done`, and Daoris's own tools on the copy.</summary>
    internal IReadOnlyList<Tool> Tools => [
        new("done", "Say the ask is done and needs no commit: what it asks changes nothing, or is already so. The line stops asking you to commit, and root may "
            + "finish it with nothing to land. Never use it for work you changed: commit that, and it is submitted.", ["why"],
            async (a, ct) =>
            {
                var why = CopyPaths.Scrubbed(a["why"], copy.Path);
                if (!await UnchangedAsync(ct))
                {
                    line.Append(new Called("done", why, Daoris.Kernel.Outcome.Refused, Reason: SessionManagerWords.RefusedCommitted));
                    return "Not noted: your copy holds a change, committed or not. Commit what is wanted (it lands through delivery) and discard the rest.";
                }
                line.Append(new SaidDone(why));
                line.Append(new Called("done", why, Daoris.Kernel.Outcome.Pass));
                return "Noted: nobody asks you to commit now. End your turn; root may finish the line with nothing to land.";
            }),
        .. Own.Tools,
    ];

    /// <summary>Whether the copy holds no change: nothing committed past its base, nothing submitted, and nothing uncommitted (git's status names no path). False while the copy a restart freed is taken again.</summary>
    internal async Task<bool> UnchangedAsync(CancellationToken ct)
    {
        if (!copyHeld) return false;
        return line.State.Submitted is null && await Options.Copies.HeadOfAsync(copy, ct) == line.State.Started.Base && !(await Options.Copies.StatusAsync(copy, ct)).Contains('\n');
    }

    OwnTools? own;
    /// <summary>Daoris's own tools on this line's copy and run alone.</summary>
    OwnTools Own => own ??= new OwnTools(Options, Key, () => copy, line.Append, () => line.State.Parts.LastOrDefault()?.Access != "readonly");

    /// <summary>The copy's head: a commit beyond the last submitted is the builder's, and goes to Delivery.</summary>
    internal async Task<bool> SubmitHeadAsync(SessionState state)
    {
        if (!CopyHeld()) return false;   // the take's end looks again
        var head = await Options.Copies.HeadOfAsync(copy, Life);
        if (head == (state.Submitted ?? state.Started.Base)) return true;
        await Options.Delivery.LandAsync(Key, new RepoId(state.Started.Repo), head, Life);
        line.Append(new Submitted(head));
        return true;
    }

    /// <summary>A host that ended took its copies' leases with it: Copies saved and freed the slot, and the branch keeps the commits. The line takes a copy of the branch again, once, at
    /// its resume and outside its gate (a take can wait in the keeper's queue for minutes): until it ends the open paths see the copy unheld and wait the way a ticket waits, and its end
    /// looks again. It returns its copy itself when it is over, as it took it.</summary>
    internal Task Retake()
    {
        lock (retakes) return retaking.IsCompleted && !copyHeld ? retaking = TakeAgainAsync() : retaking;
    }

    async Task TakeAgainAsync()
    {
        using var stop = retakeStop = CancellationTokenSource.CreateLinkedTokenSource(Life);
        try
        {
            CopyLease? taken = null;
            try { await Options.Copies.HeadOfAsync(copy, stop.Token); }
            catch (CopyRefusedException e) when (e.Reason.Key == CopyRefusedException.NotHeld)
            {
                var started = line.State.Started;
                taken = await Options.Copies.TakeAsync(new CopyRequest(new RepoId(started.Repo), id, id, id), stop.Token);
            }
            await line.WithGate(async () =>
            {
                if (line.State.Over) { if (taken is not null) await Options.Copies.ReturnAsync(taken, CancellationToken.None); return; }   // stopped or closed meanwhile: its end is written before its copy is returned
                if (taken is not null) copy = taken;
                copyHeld = true;
                if (takeFailed) { takeFailed = false; if (line.State.Waits?.StartsWith("fault:", StringComparison.Ordinal) == true) line.Append(new Waits("")); }
            });
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { takeFailed = true; line.Fault(e); return; }   // its timer's look takes it again
        _ = line.LookAsync(Life);
    }

    /// <summary>Whether the line holds its copy now: where it does not, its take runs (see <see cref="Retake"/>) and nothing here waits for it.</summary>
    internal bool CopyHeld()
    {
        if (!copyHeld) _ = Retake();
        return copyHeld;
    }

    bool copyHeld = true, takeFailed;
    internal bool Held => copyHeld;
    /// <summary>The take that runs now, or the last one that ended.</summary>
    internal Task Taking { get { lock (retakes) return retaking; } }
    /// <summary>A line found on disk holds no copy until its take ends; one nothing resumes never does.</summary>
    internal bool Unheld { set => copyHeld = !value; }
    readonly object retakes = new();
    Task retaking = Task.CompletedTask;
    CancellationTokenSource? retakeStop;

    bool copyGone;   // the copy was returned, or found freed, in this process

    /// <summary>Returns the copy the line holds (one a restart freed is already), before anything that can fail at the line's exit: nothing after needs it, and a close that keeps failing
    /// must not hold a slot.</summary>
    internal async Task ReturnCopyAsync()
    {
        if (copyGone) return;
        try { retakeStop?.Cancel(); } catch (ObjectDisposedException) { }   // a take still waiting ends with the line
        try { await Options.Copies.ReturnAsync(copy, CancellationToken.None); }
        catch (CopyRefusedException) { }   // already returned, or freed with the host that ended
        copyGone = true;
    }

    /// <summary>Root's *Finish*: Daoris's words to wrap up, a held word like any other: told at a running turn's end, and a parked line wakes for them. A line whose builder said its ask needs no
    /// commit, idle with its copy unchanged, ends Done with nothing to land instead, decided and written in one hold of the gate.</summary>
    internal async Task FinishAsync(Actor by, CancellationToken ct)
    {
        line.Require(by, Acts.Close);
        if (line.State.Over) throw Session.Refused("over", "the line is over");
        if (!Held)   // outside the gate: nothing of the line waits behind this act, and it waits for the take alone
        {
            var taking = Taking;
            await taking.WaitAsync(ct);
            if (!Held) throw Session.Refused("copy", "the line's copy could not be taken again: wait for its next try");
        }
        Session.Part? ending = null;
        var unchanged = false;
        await line.WithGate(async () =>
        {
            var state = line.State;
            if (state.Over) throw Session.Refused("over", "the line is over");
            if (state is { Running: false } && (state.SaidDone || line.Waiting && state.Open is null) && await UnchangedAsync(ct))   // nothing to wrap up: the builder said done, or no part runs while the next waits for the machine
            {
                line.Withdraw();
                line.Append(new Stopped("Root finished the line with nothing to land.", null, by.Id, by.Id));
                (ending, unchanged) = (line.Current, true);
                return;
            }
            await line.HoldFinishingAsync(state, by);   // nothing to land: the line's own words to wrap up
        }, ct);
        if (unchanged) await EndedAsync(ending, ct);
    }

    /// <summary>The line's exit, once its session is closed or declined: the copy is returned if it is not yet, then what Daoris made on the repository is tidied, and the watch of the landing
    /// ends, so an ended session holds no task or channel. A kill between is done by the look.</summary>
    internal async Task FinishedAsync()
    {
        if (line.State is not { Over: true, Tidied: false }) return;
        await ReturnCopyAsync();
        await TidyAsync();
        if (line.State.Tidied) watching?.Cancel();
    }

    /// <summary>Watches the landing's facts for the landing's own life: a red's findings become an ordinary word, a landing is recorded and closes the
    /// session, a stop of the landing stops the line. A failure in one fact's handling is a fault, whose timer does it again; nothing ends the loop but the
    /// landing's end.</summary>
    internal void Watch()
    {
        watching = CancellationTokenSource.CreateLinkedTokenSource(Life);
        var over = watching.Token;   // the line's end ends the watch
        _ = Task.Run(() => WatchAsync(over));
    }

    CancellationTokenSource? watching;

    async Task WatchAsync(CancellationToken over)
    {
        string? candidate = null, onLine = null;
        var seen = 0;
        try
        {
            await foreach (var fact in Options.Delivery.Watch(Key, over))
            {
                seen++;
                try
                {
                    switch (fact)
                    {
                        case Land land: onLine = land.Line; break;
                        case DeliverySubmitted submitted: candidate = submitted.Candidate.Commit; break;
                        case Red red:   // every end of the act for a candidate: a check's on the merge result, a conflict's, a decision's yes
                            var key = $"red:{seen}" + (red.Moved ? ":moved" : "") + (red.Review ? ":review" : "");   // a check the candidate moved: the line's declaration runs it all the same; a review's red is marked, so no name tells it
                            if (line.State.Words.Any(w => w.Key == key)) break;
                            var rest = red.Findings.Length > FindingsCap ? line.Spilled("red", red.Findings) : null;   // the builder is told the file, no row shows it
                            var moved = red.Moved ? StoryRows.CheckMoved : "";
                            await line.Keep(state => state.Words.Any(w => w.Key == key) ? null : new Said(state.Words.Count + 1, $"{red.Requirement}{StoryRows.IsRed}{red.Findings[..Math.Min(FindingsCap, red.Findings.Length)]}{moved}",
                                Level.Ordinary, "delivery", key, red.Requirement, rest, red.Commit.Length == 0 ? null : red.Commit), Life);
                            break;
                        case Landed landed:
                            if (line.State.Landing is null) line.Append(new LandedOn(landed.Witness, onLine!, candidate ?? line.State.Submitted!, landed.Before));
                            line.Asks.End();   // the landing is seen: no ask of its builder waits on the slower calls the line makes under its lock
                            await line.WithdrawUnwantedAsync();   // nor does a say it left open
                            await LandedAsync();
                            break;
                        case DeliveryStopped stopped when !line.State.Over: await StopAsync(stopped.Reason, Life, lines.Self, stopped.Said); break;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException) { line.Fault(e); }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { line.Fault(e); }
    }

    /// <summary>Exits the session on the landed tip, once Copies' proof says the line holds it; then lets the builder's part go.</summary>
    internal async Task LandedAsync()
    {
        await line.Gate.WaitAsync(Life);
        try
        {
            var state = line.State;
            if (state.Tip is not null || state.Landing is not { } landing) return;
            line.Withdraw();
            await line.EndPartAsync(line.Current);   // the landing is seen: the builder's process goes before its copy does
            await ReturnCopyAsync();
            var proof = await Options.Copies.IsOnAsync(new RepoId(state.Started.Repo), landing.Candidate, landing.Line, Life);
            if (proof.Answer != Landing.Landed) throw new InvalidOperationException($"{landing.Line}@{landing.Tip} is not on the line: {proof.Answer}");
            await Options.Work.ExitAsync(Key, $"{landing.Line}@{landing.Tip}", null, lines.Self, Life);
            if (!state.Changed && await Options.Copies.WorkOfAsync(new RepoId(state.Started.Repo), landing.Tip, landing.Before ?? state.Started.Base, Life) is var work)   // the line before it landed to after
                line.Append(new LandedFiles(work.Commit, work.Message, [.. work.Files.Select(f => new LandedChange(f.Path, f.Added, f.Removed, f.Binary))]));
            line.Append(new Closed(landing.Tip));
        }
        finally { line.Gate.Release(); }
        await FinishedAsync();
    }

    /// <summary>Once the line returned its copy, at its landing or its stop: what Daoris made for the line on the repository is removed (Copies' `TidyAsync`: the
    /// proof copy's branch whatever its tip, the line's own where its work is on the line), and the branches that stay are the line's to say. Git's refusal is no fault
    /// (a copy's branch is taken up by the next tidy); any other is, and the look does it again.</summary>
    async Task TidyAsync()
    {
        if (line.State is not { Over: true, Tidied: false } state) return;
        var on = state.Landing?.Line ?? state.Started.Line;   // as recorded: a declaration since refused holds nothing
        IReadOnlyList<string> kept = [];
        try { kept = await Options.Copies.TidyAsync(new RepoId(state.Started.Repo), on, [id], ["prove/" + id], Life); }
        catch (CopyRefusedException) { }
        line.Append(new Tidied(kept.Count == 0 ? null : kept));
    }

    /// <summary>Stops the part and its landing (none where it never committed), returns its copy, then declines the session with the reason; `said` is the reason in the catalogue's words, where the landing
    /// or the window gave them.</summary>
    internal async Task StopAsync(string reason, CancellationToken ct, Actor by, Daoris.Kernel.Rows.Words? said = null)
    {
        Session.Part? part;
        await line.Gate.WaitAsync(ct);
        try
        {
            var state = line.State;
            if (state.Stopped is not null || state.Tip is not null) return;
            line.Withdraw();
            line.Append(new Stopped(reason, said, Actor: by.Id));
            part = line.Current;
        }
        finally { line.Gate.Release(); }
        await EndedAsync(part, ct);
    }

    /// <summary>A line just stopped or finished unchanged: its part ends, then its landing, copy and session are released (declined, or closed with nothing landed); what
    /// its release could not do, the fault's timer does again.</summary>
    async Task EndedAsync(Session.Part? part, CancellationToken ct)
    {
        await line.EndPartAsync(part);
        await line.Guarded(() => ReleaseAsync(ct));
    }

    internal async Task ReleaseAsync(CancellationToken ct)
    {
        var state = line.State;
        if (state.Stopped is not { } reason) return;
        if (!state.Released)
        {
            await ReturnCopyAsync();
            await Options.Delivery.StopAsync(Key, reason, ct);
            await Options.Work.ExitAsync(Key, null, state.UnchangedBy is not null ? null : string.IsNullOrWhiteSpace(reason) ? "stopped" : reason, Options.Actors.Get(state.StoppedBy ?? "") ?? lines.Self, ct);
            await line.WithdrawUnwantedAsync();
            line.Append(new Released());
        }
        await FinishedAsync();
    }
}
