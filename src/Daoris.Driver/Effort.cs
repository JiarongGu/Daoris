using Daoris.Runtime;

namespace Daoris.Driver;

/// <summary>A program's answer to a request for a level of effort: the one it says it is at now, why it refused, or that it does not know the request.</summary>
public sealed record EffortAnswer(string? Level = null)
{
    public string? Refused { get; init; }
    public bool Unknown { get; init; }
}

/// <summary>Another effort between two turns, in the life that has the conversation already (note 200). A driver says how its program is asked and passes on
/// what the program then says it is at. That word alone makes a change: having accepted a request is none. Where no change is told, the program is at the level
/// it had, or this life is over.</summary>
public abstract partial class StreamRun : IEffortRun
{
    static readonly TimeSpan EffortTakes = TimeSpan.FromSeconds(15);

    sealed class Change(string? asked)
    {
        public string? Asked => asked;
        public readonly TaskCompletionSource<bool> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? From, Instead;
        public Func<string?, bool> Took = _ => false;
        public Func<string?, string?>? Kept;
        public bool Back;
    }

    Change? change;
    bool turning;

    /// <summary>A change is under way, and whether the program is being put back to the level it had.</summary>
    protected bool Moving => change is not null;
    protected bool Returning => change is { Back: true };

    /// <summary>Asks for this level with <see cref="MoveEffort"/>, or settles it without the program. No turn is open. A driver with no such request has none.</summary>
    protected virtual void SetEffort(string? effort) => EffortSettled(false);

    /// <summary>Sends the request for a level. What comes of it goes to <see cref="EffortAnswered"/>.</summary>
    protected virtual void PutEffort(string? level) => throw new NotSupportedException();

    /// <param name="from">What the program last said it is at.</param>
    /// <param name="took">Whether a level it names is what was asked for.</param>
    /// <param name="kept">Why it is refused where the program stays at its level. Without it another opening is left to try.</param>
    protected void MoveEffort(string? from, string? to, Func<string?, bool> took, Func<string?, string?>? kept = null)
    {
        if (took(from))
        {
            EffortSettled(true);
            return;
        }
        (change!.From, change.Took, change.Kept) = (from, took, kept);
        PutEffort(to);
    }

    protected void EffortAnswered(EffortAnswer answer)
    {
        if (change is not { } now) return;
        if (now.Back)
        {
            // The level it went to by itself was asked for by nobody, and it must not go on there under the name of another.
            if (answer is { Refused: null, Unknown: false } && answer.Level == now.From) End(now.Instead);
            else Close($"the program did not go back to {now.From ?? "its own"} effort");
        }
        else if (answer.Unknown) EffortSettled(false);
        else if (answer.Refused is { } why) EffortRefused(why);
        else if (now.Took(answer.Level)) EffortSettled(true);
        else if (answer.Level == now.From) End(now.Kept?.Invoke(answer.Level));
        else
        {
            now.Back = true;
            now.Instead = now.Asked is null ? null : $"the program would run at {answer.Level ?? "no"} effort, not {now.Asked}";
            PutEffort(now.From);
        }

        void End(string? refusal)
        {
            if (refusal is null) EffortSettled(false);
            else EffortRefused(refusal);
        }
    }

    protected void EffortSettled(bool changed)
    {
        change?.Done.TrySetResult(changed);
        change = null;
    }

    protected void EffortRefused(string why)
    {
        change?.Done.TrySetException(new InvalidOperationException(why));
        change = null;
    }

    void Unsettled(string reason)
    {
        change?.Done.TrySetException(new IOException(reason));
        change = null;
    }

    async Task<bool> IEffortRun.SetEffort(string? effort, CancellationToken ct)
    {
        var mine = new Change(effort);
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (!ready || Closing || writeFailure is not null) throw new InvalidOperationException("the run is over");
            if (turning) throw new InvalidOperationException("a turn is open");
            if (change is not null) throw new InvalidOperationException("an effort is being set");
            change = mine;
            try { SetEffort(effort); }
            catch
            {
                change = null;
                throw;
            }
        }
        try { return await mine.Done.Task.WaitAsync(EffortTakes, clock, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            lock (gate)
            {
                if (change != mine) throw;
                change = null;
                Close("the change of effort was not answered");
            }
            throw;
        }
    }
}
