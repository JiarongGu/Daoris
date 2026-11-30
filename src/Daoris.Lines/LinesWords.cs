using Daoris.Kernel.Rows;

namespace Daoris.Lines;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese. What a part is told is Daoris's one English
/// (Brief.cs), not chrome.</summary>
internal static class LinesWords
{
    public const string WaitsRun = "lines.waits.run", WaitsNobody = "lines.waits.nobody", WaitsSupervisor = "lines.waits.supervisor",
        WaitsEnded = "lines.waits.ended", WaitsFault = "lines.waits.fault", WaitsUncertain = "lines.waits.uncertain";
    public const string PartRunning = "lines.part.running", PartEnded = "lines.part.ended";
    public const string ActSay = "lines.act.say", ActStop = "lines.act.stop";
    public const string RefusedVerb = "lines.refused.verb", RefusedRow = "lines.refused.row", RefusedWords = "lines.refused.words";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));
}
