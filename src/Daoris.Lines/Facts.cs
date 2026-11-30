using System.Text.Json.Serialization;

namespace Daoris.Lines;

/// <summary>One fact of a line's log; nothing else about a line is stored, its state is the fold of these. A word is kept (`Said`)
/// before anyone is told it was said, and settled (`Delivered`) before it is told, so a crash between never sends it twice.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Started), "started")]
[JsonDerivedType(typeof(PartOpened), "part-opened")]
[JsonDerivedType(typeof(PartTier), "part-tier")]
[JsonDerivedType(typeof(Said), "said")]
[JsonDerivedType(typeof(Delivered), "delivered")]
[JsonDerivedType(typeof(TurnEnded), "turn-ended")]
[JsonDerivedType(typeof(PartEnded), "part-ended")]
[JsonDerivedType(typeof(Submitted), "submitted")]
[JsonDerivedType(typeof(Waits), "waits")]
[JsonDerivedType(typeof(Stopped), "stopped")]
[JsonDerivedType(typeof(Closed), "closed")]
public abstract record LineFact;

/// <summary>The quest as taken (its title, brief and the ask's words as written), the run, and the copy the run took: its path goes to the
/// builder, never to a row. Base is the commit the copy stood on, which is not the builder's work.</summary>
public sealed record Started(string Quest, string Repo, string Run, string Branch, string Title, string Brief, string AskWords, string Base,
    string CopyId, string CopyPath, string Agent) : LineFact;
public sealed record PartOpened(int Part, string Agent, string Account, string Conversation, string Why) : LineFact;
/// <summary>The tier that actually ran, as the agent acknowledged it.</summary>
public sealed record PartTier(int Part, string? Ran) : LineFact;
/// <summary>Key names where a word came from (a red's answer), so a replay of that source adds it once.</summary>
public sealed record Said(int Word, string Words, Level Level, string By, string? Key) : LineFact;
public sealed record Delivered(int Word) : LineFact;
/// <summary>Last is the part's last message of the turn, bounded. WaitsOnBuild: no new commit while the run waits for one.</summary>
public sealed record TurnEnded(int Part, bool Committed, bool WaitsOnBuild, string Last) : LineFact;
public sealed record PartEnded(int Part, string How) : LineFact;
public sealed record Submitted(string Commit) : LineFact;
/// <summary>Why the line waits on someone: `nobody`, `supervisor`, `ended:&lt;kind&gt;` or `fault:&lt;why&gt;`. Cleared when a turn begins.</summary>
public sealed record Waits(string Why) : LineFact;
public sealed record Stopped(string Reason) : LineFact;
/// <summary>The quest closed Done on this landed tip.</summary>
public sealed record Closed(string Tip) : LineFact;

internal sealed record PartView(int Id, string Agent, string Account, string Conversation, string Why, DateTimeOffset At, string? Tier, string? Ended, DateTimeOffset EndedAt);
internal sealed record WordView(int Id, string Words, Level Level, string By, string? Key, bool Delivered);
internal sealed record TurnView(int Part, string Last);

/// <summary>A line as its facts leave it.</summary>
internal sealed record LineState(
    Started Started, IReadOnlyList<PartView> Parts, IReadOnlyList<WordView> Words, IReadOnlyList<TurnView> Turns, bool Running,
    string? Submitted, int Streak, string? Waits, string? Stopped, string? Tip, DateTimeOffset Since)
{
    public PartView? Open => Parts.LastOrDefault(p => p.Ended is null);
    public IReadOnlyList<WordView> Pending => [.. Words.Where(w => !w.Delivered)];
    public bool Over => Stopped is not null || Tip is not null;

    public static LineState Of(IEnumerable<(DateTimeOffset At, LineFact Fact)> facts)
    {
        LineState? state = null;
        foreach (var (at, fact) in facts)
        {
            if (fact is Started started) { state = new LineState(started, [], [], [], false, null, 0, null, null, null, at); continue; }
            if (state is null) continue;
            state = (fact switch
            {
                PartOpened p => state with
                {
                    Parts = [.. state.Parts, new PartView(p.Part, p.Agent, p.Account, p.Conversation, p.Why, at, null, null, at)], Running = true, Waits = null,
                },
                PartTier t => state with { Parts = [.. state.Parts.Select(p => p.Id == t.Part ? p with { Tier = t.Ran } : p)] },
                Said s => state with { Words = [.. state.Words, new WordView(s.Word, s.Words, s.Level, s.By, s.Key, false)] },
                Delivered d => state with { Words = [.. state.Words.Select(w => w.Id == d.Word ? w with { Delivered = true } : w)], Running = true, Waits = null },
                TurnEnded t => state with
                {
                    Running = false, Turns = [.. state.Turns, new TurnView(t.Part, t.Last)],
                    Streak = t.WaitsOnBuild && !t.Committed ? state.Streak + 1 : 0,
                },
                PartEnded e => state with { Running = false, Parts = [.. state.Parts.Select(p => p.Id == e.Part ? p with { Ended = e.How, EndedAt = at } : p)] },
                Submitted s => state with { Submitted = s.Commit },
                Waits w => state with { Waits = w.Why },
                Stopped s => state with { Stopped = s.Reason, Running = false },
                Closed c => state with { Tip = c.Tip },
                _ => state,
            }) with { Since = at };
        }
        return state ?? throw new InvalidOperationException("a line's log starts with the quest it took");
    }
}
