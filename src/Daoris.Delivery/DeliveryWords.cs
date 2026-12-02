using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
internal static class DeliveryWords
{
    public const string CallRoute = "delivery.call.route", CallEnded = "delivery.call.ended", CallEndedBare = "delivery.call.ended.bare";
    public const string WaitsBuilder = "delivery.waits.builder", WaitsRequirement = "delivery.waits.requirement", WaitsCode = "delivery.waits.code",
        WaitsLease = "delivery.waits.lease", WaitsLanding = "delivery.waits.landing", WaitsConflict = "delivery.waits.conflict", WaitsGit = "delivery.waits.git", WaitsFault = "delivery.waits.fault",
        WaitsPush = "delivery.waits.push", WaitsRoute = "delivery.waits.route", WaitsAbandoned = "delivery.waits.abandoned";
    public const string RequirementReader = "delivery.requirement.reader", RequirementOwner = "delivery.requirement.owner",
        EvidenceGate = "delivery.evidence.gate", EvidenceAgent = "delivery.evidence.agent", EvidenceHolder = "delivery.evidence.holder";
    public const string RunTitle = "delivery.run.title", RunCommit = "delivery.run.commit";
    public const string ProcessRunning = "delivery.process.running", ReaderReading = "delivery.reader.reading", ReaderTier = "delivery.reader.tier";
    public const string ActStop = "delivery.act.stop";
    public const string SetupUnparsed = "delivery.setup.stop.unparsed", SetupNotGit = "delivery.setup.stop.not-git", SetupNoLine = "delivery.setup.stop.no-line", SetupOffLine = "delivery.setup.stop.off-line", SetupDirty = "delivery.setup.stop.dirty", SetupValue = "delivery.setup.stop.value",
        SetupDoctrine = "delivery.setup.stop.doctrine", SetupMissing = "delivery.setup.stop.missing", SetupLate = "delivery.setup.stop.late", SetupIgnored = "delivery.setup.stop.ignored", SetupIdentity = "delivery.setup.stop.identity", SetupCastUnreadable = "delivery.setup.stop.casting",
        SetupMoved = "delivery.setup.moved", SetupRefusedDoctrine = "delivery.setup.refused.doctrine", SetupRefusedLate = "delivery.setup.refused.late", SetupUnplanned = "delivery.setup.refused.unplanned",
        SetupFault = "delivery.setup.refused.fault", SetupRefusedCasting = "delivery.setup.refused.casting", SetupRefusedPush = "delivery.setup.refused.push",
        SetupWarnFamily = "delivery.setup.warn.family", SetupWarnFamilyWhy = "delivery.setup.warn.family.why", SetupWarnCast = "delivery.setup.warn.cast", SetupWarnCastWhy = "delivery.setup.warn.cast.why";
    public const string RefusedVerb = "delivery.refused.verb", RefusedRow = "delivery.refused.row";
    /// <summary>Why Delivery stopped a run, as the line's story says it.</summary>
    public const string StopHolder = "delivery.stop.holder", StopUnanswered = "delivery.stop.unanswered", StopUndecided = "delivery.stop.undecided", StopConflict = "delivery.stop.conflict",
        StopAbandoned = "delivery.stop.abandoned", RequirementGate = "delivery.requirement.gate";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    /// <summary>A requirement in words: the reader's and the owner's by their own words, a gate by its name.</summary>
    public static Words Requirement(string name) => name switch { "reader" => new(RequirementReader), "owner" => new(RequirementOwner), _ => Say(RequirementGate, ("name", name)) };

    /// <summary>Words whose parts are words themselves, said in the reader's language in their place.</summary>
    public static Words Parted(string key, params (string Name, Words Part)[] parts) => new(key, null, parts.ToDictionary(p => p.Name, p => p.Part));
}
