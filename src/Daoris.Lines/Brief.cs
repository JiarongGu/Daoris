using System.Text;

namespace Daoris.Lines;

/// <summary>What a part is told, as pure functions of the line's facts: no model, no tool output, no thoughts, no account's name.</summary>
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

    /// <summary>The words every first prompt opens with: the work, the branch, the rule for ending a turn, the maker's trailer.</summary>
    public static string Standing(Started line, string? trailer)
    {
        var text = new StringBuilder();
        text.Append($"You are the builder for the quest \"{line.Title}\". You work in your own copy of the repository, on the branch `{line.Branch}`. ");
        text.Append("Commit your work on this branch and end your turn when it is ready.");
        if (trailer is not null) text.Append($" End each commit message with this line: {trailer}");
        return text.ToString();
    }

    /// <summary>The brief: it says it is not the agent's memory, then the ask as written, the quest's brief, each earlier turn's last message
    /// (the newest kept first when the bound bites), the last red's findings and the commits submitted. Past the bound the oldest turns drop
    /// first and the brief says how many.</summary>
    public static string Of(LineState line, int bound)
    {
        var fixedPart = new StringBuilder();
        fixedPart.Append("This brief is not your memory. It is what Daoris kept of this line, written without a model; trust the repository over it.\n\n");
        fixedPart.Append($"The ask, as written:\n{line.Started.AskWords}\n\nThe quest's brief:\n{line.Started.Brief}\n");
        var red = line.Words.LastOrDefault(w => w.By == "delivery");
        var tail = new StringBuilder();
        if (red is not null) tail.Append($"\nThe last red's findings:\n{red.Words}\n");
        if (line.Submitted is not null) tail.Append($"\nThe last commit submitted: {line.Submitted}\n");

        var turns = line.Turns.Select(t => $"Part {t.Part}'s last message of a turn:\n{Cap(t.Last)}\n").ToList();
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

    static string Cut(int dropped) => dropped == 0 ? "" : $"\n[{dropped} earlier turn{(dropped == 1 ? " was" : "s were")} left out to fit the bound.]\n";

    static string Cap(string text) => text.Length <= TurnCap ? text : text[..TurnCap] + " [cut]";
}
