using Daoris.Kernel.Rows;

namespace Daoris.Sessions;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese. What a part is told is Daoris's one English
/// (Brief.cs), not chrome.</summary>
internal static class SessionManagerWords
{
    public const string WaitsLanding = "lines.waits.landing", WaitsParked = "lines.waits.parked", WaitsWord = "lines.waits.word", WaitsPart = "lines.waits.part", WaitsSay = "lines.waits.say", WaitsNobody = "lines.waits.nobody", WaitsSupervisor = "lines.waits.supervisor", WaitsStalled = "lines.waits.stalled",
        WaitsEnded = "lines.waits.ended", WaitsFault = "lines.waits.fault", WaitsUncertain = "lines.waits.uncertain", WaitsPlace = "lines.waits.place", WaitsRetry = "lines.waits.retry", WaitsRetryAccount = "lines.waits.retry.account", WaitsTransient = "lines.waits.transient", WaitsTransientSpent = "lines.waits.transient-spent", WaitsPermission = "lines.waits.permission", WaitsLimit = "lines.waits.limit",
        WaitsLimitUnknown = "lines.waits.limit-unknown", WaitsStopped = "lines.waits.stopped";
    public const string CallTool = "lines.call.tool", CallPermission = "lines.call.permission", CallPermissionBare = "lines.call.permission-bare", CallAnswered = "lines.call.answered", CallAnsweredBare = "lines.call.answered.bare",
        CallTold = "lines.call.told", CallAllowed = "lines.call.allowed", VerdictRole = "lines.verdict.role", VerdictRoot = "lines.verdict.root",
        RefusedOwn = "lines.call.refused.own", RefusedDenied = "lines.call.refused.denied", RefusedUnknown = "lines.call.refused.unknown", RefusedCycle = "lines.call.refused.cycle", RefusedNoPanel = "lines.call.refused.no-panel",
        CallRan = "lines.call.ran", CallRanBare = "lines.call.ran.bare", RefusedPlace = "lines.call.refused.place", RefusedCheck = "lines.call.refused.check", RefusedReadOnly = "lines.call.refused.readonly";
    public const string FactRepo = "lines.fact.repo", FactAccess = "lines.fact.access", FactLanded = "lines.fact.landed", FactAccount = "lines.fact.account", AccessFull = "lines.access.full",
        AccessAsks = "lines.access.asks", AccessAsksAllowed = "lines.access.asks-allowed", AccessRead = "lines.access.read", AccessOwn = "lines.access.own", AccessReview = "lines.access.review",
        AccessUnreported = "lines.access.unreported", AccessSaid = "lines.access.said";
    public const string PartTool = "lines.part.tool", PartName = "lines.part.name", NotReported = "lines.not-reported", NotKept = "lines.not-kept", McpGiven = "lines.mcp.given", ContextShare = "lines.context.share", Tokens = "lines.tokens", SentBrief = "lines.sent.brief", SentTools = "lines.sent.tools",
        SentWords = "lines.sent.words", SentEstimate = "lines.sent.estimate", SentOwn = "lines.sent.own", ServerGiven = "lines.server.given", ServerConnected = "lines.server.connected",
        ServerAnswered = "lines.server.answered", ServerFailed = "lines.server.failed";
    public const string PartRunning = "lines.part.running", PartEnded = "lines.part.ended", PartThinking = "lines.part.thinking", PartIdle = "lines.part.idle", PartPermission = "lines.part.permission", PartLimited = "lines.part.limited",
        PartLimitedUnknown = "lines.part.limited-unknown", PartSilent = "lines.part.silent", WordQueued = "lines.word.queued", WordNextWord = "lines.word.next-word", WordHeld = "lines.word.held";
    public const string ActSay = "lines.act.say", FormWords = "lines.form.words", ActStop = "lines.act.stop", ActHandOver = "lines.act.hand-over", ActHandTo = "lines.act.hand-to", ActSayNow = "lines.act.say-now", ActFinish = "lines.act.finish", ActStopTurn = "lines.act.stop-turn", ActGoOn = "lines.act.go-on", ActSendNow = "lines.act.send-now", ActRemove = "lines.act.remove", ActEdit = "lines.act.edit";
    /// <summary>The sentence under each act (`Do` adds the suffix to the act's own key); named here so that the catalogue holds no key nobody emits.</summary>
    public const string ActSayTip = "lines.act.say.tip", ActSayNowTip = "lines.act.say-now.tip", ActStopTip = "lines.act.stop.tip", ActHandOverTip = "lines.act.hand-over.tip", ActFinishTip = "lines.act.finish.tip", ActStopTurnTip = "lines.act.stop-turn.tip",
        ActGoOnTip = "lines.act.go-on.tip", ActSendNowTip = "lines.act.send-now.tip", ActRemoveTip = "lines.act.remove.tip", ActEditTip = "lines.act.edit.tip";
    public const string StoryStarted = "lines.story.started", StoryPartOpened = "lines.story.part-opened", StorySaid = "lines.story.said", StorySaidAt = "lines.story.said-at", StoryTurn = "lines.story.turn",
        StoryPartEnded = "lines.story.part-ended", StorySubmitted = "lines.story.submitted", StoryStopped = "lines.story.stopped", StoryLanded = "lines.story.landed", StoryClosed = "lines.story.closed",
        StorySaidLines = "lines.story.said-lines", StoryNudgeCommit = "lines.story.nudge.commit", StoryRedCheck = "lines.story.red.check", StoryRedCheckMoved = "lines.story.red.check-moved", StoryRedReview = "lines.story.red.review",
        StoryRedConflict = "lines.story.red.conflict", StoryRedRoute = "lines.story.red.route", StoryRedStopped = "lines.story.red.stopped", StoryUnchanged = "lines.story.unchanged",
        StoppedBy = "lines.stopped.by", WaitsDone = "lines.waits.done", RefusedCommitted = "lines.call.refused.committed", FactKept = "lines.fact.kept", TierUntold = "lines.tier.untold", EndDone = "lines.end.done", EndParked = "lines.end.parked", EndCancelled = "lines.end.cancelled",
        EndLost = "lines.end.lost", EndLimit = "lines.end.limit", EndAccess = "lines.end.access", EndTransient = "lines.end.transient", EndFatal = "lines.end.fatal", StoryTurnStopped = "lines.story.turn-stopped", StoryFinishing = "lines.story.finishing", StoryTakenBack = "lines.story.taken-back",
        StoryHeardRoot = "lines.story.heard.root", StoryHeardPart = "lines.story.heard.part", StoryHeardPartLate = "lines.story.heard.part-late", StoryHeardSupervisor = "lines.story.heard.supervisor", StoryHeardTimeout = "lines.story.heard.timeout", StoryEnded = "lines.story.ended";
    public const string RefusedVerb = "lines.refused.verb", RefusedRow = "lines.refused.row";
    /// <summary>Each act's refusals, `lines.refused.&lt;verb&gt;.&lt;reason&gt;`: the reason a session gives (<see cref="SessionRefusedException.Reason"/>), or the words a press lacks.</summary>
    public const string RefusedSayWords = "lines.refused.say.words", RefusedSayNowWords = "lines.refused.say-now.words", RefusedEditWords = "lines.refused.edit.words",
        RefusedEditGone = "lines.refused.edit.gone", RefusedRemoveGone = "lines.refused.remove.gone", RefusedSendNowGone = "lines.refused.send-now.gone",
        RefusedStopTurnIdle = "lines.refused.stop-turn.idle", RefusedFinishOver = "lines.refused.finish.over", RefusedFinishAsked = "lines.refused.finish.asked", RefusedFinishPermission = "lines.refused.finish.permission", RefusedEditPermission = "lines.refused.edit.permission", RefusedRemovePermission = "lines.refused.remove.permission",
        RefusedHandOverClosed = "lines.refused.hand-over.closed", RefusedHandOverStopped = "lines.refused.hand-over.stopped",
        RefusedHandOverUnknown = "lines.refused.hand-over.unknown", RefusedHandOverSame = "lines.refused.hand-over.same", RefusedHandOverNoAccount = "lines.refused.hand-over.no-account",
        RefusedGoOnClosed = "lines.refused.go-on.closed", RefusedGoOnStopped = "lines.refused.go-on.stopped", RefusedGoOnSame = "lines.refused.go-on.same";

    /// <summary>How a session ended, as the catalogue says it (`lines.end.done`, one of the `End` keys), never its kind's name.</summary>
    public static Words Ended(string how) => new("lines.end." + how.ToLowerInvariant());

    /// <summary>An act: the short word on its press under `key`, and the sentence that says what it does under `key.tip`, which the window shows as its tip.</summary>
    public static RowAction Do(string verb, string key, bool confirm, bool needs = false, params (string Name, string Value)[] args) => new(verb, Say(key, args), confirm, needs, Say(key + ".tip", args));

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));
}
