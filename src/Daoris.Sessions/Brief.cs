using System.Text;

namespace Daoris.Sessions;

/// <summary>What a part is told, as pure functions of the session's facts: no model, no tool output, no thoughts, no account's name.</summary>
static class Brief
{
    /// <summary>The first prompt must fit this many characters; past <see cref="FileAbove"/> the brief goes to a file the prompt names.</summary>
    public const int PromptLimit = 32_767, FileAbove = 30_000;
    const int TurnCap = 4_000;

    /// <summary>A Han, kana or Hangul character weighs 3, any other 1, so a bound on weight bounds what a prompt costs in either script.</summary>
    public static int Weight(string text)
    {
        var weight = 0;
        foreach (var c in text) weight += c is (>= '぀' and <= 'ヿ') or (>= '㐀' and <= '䶿') or (>= '一' and <= '鿿') or (>= 'ᄀ' and <= 'ᇿ') or (>= '가' and <= '힯') ? 3 : 1;
        return weight;
    }

    /// <summary>What a brief may weigh (a Han, kana or Hangul character weighs 3).</summary>
    public const int Bound = 40_000;

    /// <summary>The words every first prompt opens with: the work, the branch, the rule for ending a turn.</summary>
    public static string Standing(string branch, string title)
    {
        var text = new StringBuilder();
        text.Append($"You are the builder for the session \"{Clip(title, 200)}\". You work in your own copy of the repository, on the branch `{branch}`. ");
        text.Append("Commit your work on this branch and end your turn when it is ready.");
        return text.ToString();
    }

    /// <summary>The brief: it says it is not the agent's memory, then the ask as written, the session's brief, each earlier turn's last message
    /// (the newest kept first when the bound bites), the last red's findings and the commits submitted. Past the bound the oldest turns drop
    /// first and the brief says how many.</summary>
    public static string Of(SessionState state, Daoris.Work.SessionWords session, int bound)
    {
        var share = bound / 4;   // what the ask, the session's brief and a red's findings may each weigh: the rest of the bound is the turns'
        var fixedPart = new StringBuilder();
        fixedPart.Append("This brief is not your memory. It is what Daoris kept of this line, written without a model; trust the repository over it.\n\n");
        if (!state.Started.Standing) fixedPart.Append($"The ask, as written:\n{ClipWeight(session.Said, share)}\n\nThe session's brief:\n{ClipWeight(session.Brief, share)}\n");   // a standing session has no ask: its owner's brief opens the prompt
        var red = state.Words.LastOrDefault(w => w.By == "delivery");
        var tail = new StringBuilder();
        if (red is not null) tail.Append($"\nThe last red's findings:\n{ClipWeight(red.Words, share)}\n");
        if (state.Submitted is not null) tail.Append($"\nThe last commit submitted: {state.Submitted}\n");

        var turns = state.Turns.Select(t => $"Part {t.Part}'s last message of a turn:\n{SessionState.WithRest(Cap(t.Last), t.Rest)}\n").ToList();
        var kept = turns.Count;
        while (kept > 0 && Weight(fixedPart.ToString()) + Weight(tail.ToString()) + turns.Skip(turns.Count - kept).Sum(Weight) + Cut(turns.Count - kept).Length > bound) kept--;

        var brief = new StringBuilder(fixedPart.ToString());
        brief.Append(Cut(turns.Count - kept));
        foreach (var turn in turns.Skip(turns.Count - kept)) brief.Append('\n').Append(turn);
        return brief.Append(tail).ToString();
    }

    /// <summary>The first prompt: the standing words and the brief, or past the limit the standing words and a line naming the file.</summary>
    public static string Prompt(string standing, string brief, Func<string, string> toFile) =>
        standing.Length + brief.Length + 2 <= FileAbove
            ? standing + "\n\n" + brief
            : standing + $"\n\nThe brief is too long to send; read it first, in the file {toFile(brief)}.";

    /// <summary>What a part is told at one turn: the held words in order, each as written (another's is a claim, said as one), while they fit
    /// <paramref name="budget"/> characters; the rest stay held for the next turn's end. A first word that alone passes it is cut and its
    /// whole goes to the file <paramref name="spill"/> names. Returns the text and the words in it.</summary>
    public static (string Text, IReadOnlyList<int> Words) Told(IReadOnlyList<WordView> pending, int budget, Func<string, string> spill, Func<string, string> called)
    {
        var told = new List<string>();
        var ids = new List<int>();
        var used = 0;
        foreach (var word in pending)
        {
            var text = SessionManagerOptions.Own(word.By) ? word.Words : $"{called(word.By)} says: {word.Words}";
            if (word.Place is { } place) text = $"Root is looking at {place}.\n{text}";   // where root is, said once ahead of the word it came with
            if (used + text.Length + 2 > budget)
            {
                if (ids.Count > 0) break;
                text = text[..(budget / 2)] + $"\n[The rest of this word is in the file {spill(text)}]";
            }
            told.Add(text);
            ids.Add(word.Id);
            used += text.Length + 2;
        }
        return (string.Join("\n\n", told), ids);
    }

    /// <summary>The text cut to <paramref name="cap"/> characters, the cut said.</summary>
    public static string Clip(string text, int cap) => text.Length <= cap ? text : text[..cap] + $" [cut: {text.Length - cap} characters left out]";

    /// <summary>The text cut so that it weighs at most <paramref name="weight"/>, the cut said.</summary>
    static string ClipWeight(string text, int weight)
    {
        if (Weight(text) <= weight) return text;
        var room = Math.Max(0, weight - 48);   // what the cut's own words weigh
        var used = 0;
        var at = 0;
        while (at < text.Length && used + Weight(text[at].ToString()) <= room) used += Weight(text[at++].ToString());
        return text[..at] + $" [cut: {text.Length - at} characters left out]";
    }

    static string Cut(int dropped) => dropped == 0 ? "" : $"\n[{dropped} earlier turn{(dropped == 1 ? " was" : "s were")} left out to fit the bound.]\n";

    static string Cap(string text) => text.Length <= TurnCap ? text : text[..TurnCap] + " [cut]";
}
