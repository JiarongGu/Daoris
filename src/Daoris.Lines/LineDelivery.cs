using Daoris.Agents;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Lines;

/// <summary>The delivery half of a builder's line, held by its <see cref="Line"/>: the copy the builder works in (taken again after a restart, returned at the line's exit), the head it submits
/// to Delivery, and the tools that act on that copy. The conversation (parts, words, moves) stays in the line, which calls in here and is called back through its internal members.</summary>
internal sealed class LineDelivery(Line line, string id, CopyLease copy)
{
    SessionId Session => new(id);
    LinesOptions Options => line.Options;
    CancellationToken Life => line.Life;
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
                    line.Append(new Called("done", why, Daoris.Kernel.Outcome.Refused, Reason: LinesWords.RefusedCommitted));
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
    OwnTools Own => own ??= new OwnTools(Options, Session, () => copy, line.Append, () => line.State.Parts.LastOrDefault()?.Access != "readonly");

    /// <summary>The copy's head: a commit beyond the last submitted is the builder's, and goes to Delivery.</summary>
    internal async Task<bool> SubmitHeadAsync(LineState state)
    {
        if (!CopyHeld()) return false;   // the take's end looks again
        var head = await Options.Copies.HeadOfAsync(copy, Life);
        if (head == (state.Submitted ?? state.Started.Base)) return true;
        await Options.Delivery.LandAsync(Session, new RepoId(state.Started.Repo), head, Life);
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
}
