using Daoris.Kernel;

namespace Daoris.Copies;

// Tests linking the host's wiring need only this declaration.
public sealed partial class CopiesService
{
    public const string Take = "copies.take@1", Proof = "copies.proof@1", Return = "copies.return@1", Usage = "copies.usage@1";
    public const string Done = "copies.done@1", Refused = "copies.refused@1";
    public const string Candidate = "copies.candidate@1", Inspect = "copies.inspect@1";
    public const string Browse = "copies.browse@1";
    public const string Prepare = "copies.prepare@1", Landed = "copies.landed@1", Settled = "copies.settled@1";
    /// <summary>Subject: a repository name. Text: its workspace. Body: the new repository's first daoris.json, as raw JSON text.
    /// Done carries the repository's absolute folder as Text.</summary>
    public const string Init = "copies.init@1";
    // Nothing asks this any more (GitBlob). A record keeps the kinds a group was made with and refuses others, so the name stays until the record's
    // version next changes (note 36).
    const string Blob = "copies.blob@1";
    const string Reserved = "copies.reserved@1", Held = "copies.held@1", Returning = "copies.returning@1",
        Saved = "copies.saved@1", Deleting = "copies.deleting@1", Removed = "copies.removed@1";
    public static Service Member { get; } = new("copies", [Reserved, Held, Returning, Saved, Deleting, Removed],
        [Take, Proof, Inspect, Return, Usage, Candidate, Prepare, Landed, Settled, Browse, Blob, Init], []);
}
