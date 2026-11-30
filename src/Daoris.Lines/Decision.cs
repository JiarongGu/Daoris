namespace Daoris.Lines;

internal enum Trigger { WordKept, TurnEnded }

/// <summary>What one trigger comes to: the answer is one of these, and it never reads an account.</summary>
internal abstract record Decision
{
    /// <summary>Tell the open, idle part these words now.</summary>
    public sealed record Resume : Decision;
    /// <summary>Stop the running turn, then go on in the same conversation with the words.</summary>
    public sealed record Interrupt : Decision;
    /// <summary>The turn ended with no commit while the run waits for one: say so once, as an ordinary word.</summary>
    public sealed record Nudge : Decision;
    /// <summary>Two such turns in a row: ask the role's supervisor.</summary>
    public sealed record Ask(string Role) : Decision;
    public sealed record Wait(string Why) : Decision;
    public sealed record Hold(string Why) : Decision;
}

/// <summary>The one pure decision: a function of the line's facts and the trigger. Moves only at a turn's end are slice 2's members.</summary>
static class Decider
{
    public const string BuildRole = "build";

    public static Decision Decide(LineState line, Trigger trigger)
    {
        if (line.Tip is not null) return new Decision.Hold("closed");
        if (line.Stopped is not null) return new Decision.Hold("stopped");
        var pending = line.Pending;
        if (trigger == Trigger.WordKept)
        {
            if (pending.Count == 0) return new Decision.Wait("nothing");
            if (line.Open is null) return new Decision.Hold("no part");
            if (!line.Running) return new Decision.Resume();
            return pending.Any(w => w.Level == Level.Now) ? new Decision.Interrupt() : new Decision.Wait("turn");
        }
        if (line.Open is null) return new Decision.Hold("no part");
        if (line.Running) return new Decision.Wait("turn");   // a word already started the next turn
        if (pending.Count > 0) return new Decision.Resume();
        return line.Streak switch
        {
            0 => new Decision.Wait("run"),
            1 => new Decision.Nudge(),
            _ => line.Asked is null ? new Decision.Ask(BuildRole) : new Decision.Wait("asked"),
        };
    }
}
