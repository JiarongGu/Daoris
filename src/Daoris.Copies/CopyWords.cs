using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
internal static class CopyWords
{
    public const string SlotIdle = "copies.slot.idle", WaitPlace = "copies.wait.place";
    public const string WaitsMax = "copies.waits.max", WaitsBudget = "copies.waits.budget", WaitsDisk = "copies.waits.disk",
        WaitsAhead = "copies.waits.ahead", WaitsYou = "copies.waits.you";
    public const string FactFolder = "copies.fact.folder", FactFolderHeld = "copies.fact.folder.held", File = "copies.file", FileBinary = "copies.file.binary";
    public const string ActRemove = "copies.act.remove", ActOpenFolder = "copies.act.open-folder";
    public const string RefusedVerb = "copies.refused.verb", RefusedRow = "copies.refused.row", RefusedHeld = CopyRefusedException.NotHeld,
        RefusedOperation = "copies.refused.open-operation", RefusedNested = "copies.refused.nested", RefusedLink = "copies.refused.link",
        RefusedRepository = "copies.refused.repository", RefusedRef = "copies.refused.ref", RefusedSave = "copies.refused.save",
        RefusedRestore = "copies.refused.restore", RefusedGit = "copies.refused.git", RefusedName = "copies.refused.name",
        RefusedKeeper = "copies.refused.keeper", RefusedConflict = "copies.refused.conflict", RefusedCheckout = "copies.refused.checkout",
        RefusedLineHeld = "copies.refused.line-held", RefusedGlob = "copies.refused.glob", RefusedMoved = CopyRefusedException.Moved, RefusedDiverged = "copies.refused.diverged",
        RefusedRemove = "copies.refused.remove", RefusedEmpty = "copies.refused.empty", RefusedBranch = "copies.refused.branch", RefusedAuthor = "copies.refused.author",
        RefusedScript = "copies.refused.script", RefusedLinkOut = "copies.refused.link-out", RefusedNode = "copies.refused.node";
    public const string Stranger = "copies.stranger", Unusable = "copies.unusable";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    public static CopyRefusedException Refuse(string message, string key, params (string Name, string Value)[] args) =>
        new(Say(key, args), message);
}
