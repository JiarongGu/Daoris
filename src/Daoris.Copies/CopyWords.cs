using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
internal static class CopyWords
{
    public const string SlotIdle = "copies.slot.idle", WaitPlace = "copies.wait.place";
    public const string WaitsMax = "copies.waits.max", WaitsBudget = "copies.waits.budget", WaitsDisk = "copies.waits.disk",
        WaitsAhead = "copies.waits.ahead", WaitsYou = "copies.waits.you";
    public const string FactFolder = "copies.fact.folder", File = "copies.file", FileBinary = "copies.file.binary";
    public const string ActRemove = "copies.act.remove", ActOpenFolder = "copies.act.open-folder";
    public const string RefusedVerb = "copies.refused.verb", RefusedRow = "copies.refused.row", RefusedHeld = CopyRefusedException.NotHeld,
        RefusedOperation = "copies.refused.open-operation", RefusedNested = "copies.refused.nested", RefusedLink = "copies.refused.link",
        RefusedRepository = "copies.refused.repository", RefusedRef = "copies.refused.ref", RefusedSave = "copies.refused.save",
        RefusedRestore = "copies.refused.restore", RefusedGit = "copies.refused.git", RefusedName = "copies.refused.name",
        RefusedKeeper = "copies.refused.keeper", RefusedConflict = "copies.refused.conflict", RefusedCheckout = "copies.refused.checkout",
        RefusedLineHeld = "copies.refused.line-held", RefusedGlob = "copies.refused.glob", RefusedMoved = CopyRefusedException.Moved, RefusedDiverged = "copies.refused.diverged",
        RefusedRemove = "copies.refused.remove";
    public const string Stranger = "copies.stranger", Unusable = "copies.unusable";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    static readonly System.Text.RegularExpressions.Regex UserInfo = new(@"\b([A-Za-z][A-Za-z0-9+.-]*://)[^\s/@'""]+@");

    /// <summary>A refusal of this unit, the one place each is made: its message (git's words, or a host's it relays, among them) has the user-info of every
    /// address in it cut (`https://user:token@host/x` is said `https://host/x`) before a row, a log or an agent reads it (D389).</summary>
    public static CopyRefusedException Refuse(string message, string key, params (string Name, string Value)[] args) =>
        new(Say(key, args), UserInfo.Replace(message, "$1"));
}
