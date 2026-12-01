using Daoris.Kernel.Rows;

namespace Daoris.Lines;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese. What a part is told is Daoris's one English
/// (Brief.cs), not chrome.</summary>
internal static class LinesWords
{
    public const string WaitsRun = "lines.waits.run", WaitsNobody = "lines.waits.nobody", WaitsSupervisor = "lines.waits.supervisor",
        WaitsEnded = "lines.waits.ended", WaitsFault = "lines.waits.fault", WaitsUncertain = "lines.waits.uncertain", WaitsPlace = "lines.waits.place", WaitsRetry = "lines.waits.retry", WaitsTransient = "lines.waits.transient", WaitsTransientSpent = "lines.waits.transient-spent", WaitsPermission = "lines.waits.permission", WaitsLimit = "lines.waits.limit";
    public const string PartRunning = "lines.part.running", PartEnded = "lines.part.ended", PartThinking = "lines.part.thinking", PartPermission = "lines.part.permission", PartLimited = "lines.part.limited", PartSilent = "lines.part.silent", WordQueued = "lines.word.queued";
    public const string ActSay = "lines.act.say", FormWords = "lines.form.words", ActStop = "lines.act.stop", ActHandOver = "lines.act.hand-over", ActSayNow = "lines.act.say-now", ActFinish = "lines.act.finish", ActStopTurn = "lines.act.stop-turn", ActGoOn = "lines.act.go-on", ActSendNow = "lines.act.send-now", ActRemove = "lines.act.remove", ActEdit = "lines.act.edit";
    public const string StoryStarted = "lines.story.started", StoryPartOpened = "lines.story.part-opened", StorySaid = "lines.story.said", StoryTurn = "lines.story.turn",
        StoryPartEnded = "lines.story.part-ended", StorySubmitted = "lines.story.submitted", StoryStopped = "lines.story.stopped", StoryLanded = "lines.story.landed", StoryClosed = "lines.story.closed";
    public const string RefusedVerb = "lines.refused.verb", RefusedRow = "lines.refused.row", RefusedWords = "lines.refused.words", RefusedAgent = "lines.refused.agent", RefusedHandOver = "lines.refused.hand-over";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));
}
