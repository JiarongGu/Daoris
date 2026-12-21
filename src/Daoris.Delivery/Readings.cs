using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Runtime.Protocol;

namespace Daoris.Delivery;

/// <summary>A reading to staff. `Avoid` names the sessions whose makers the reader avoids, in order: the author, then the earlier reader.</summary>
public sealed record ReadingRequest(Check Check, CopyLease Copy, string Brief, IReadOnlyList<string> Avoid, DateTimeOffset Deadline);
public sealed record ReadReport(string Session, string? Result, string? Reason, ReaderCompletion? Reader = null, bool Expired = false);
public sealed record Review(string Session, string Provider, string Model, string? Effort, string Family, bool Fallback,
    string Revision, string Patch, string Verdict, string Findings, string? PatchId);

public sealed partial class DeliveryService
{
    // A reader avoids the author's maker first, then the earlier reader's. Only the runtime knows
    // the family a session's model belongs to, so the request names sessions and the runtime marks a fall-back.
    sealed class Readers(string maker, List<Requirement> earlier)
    {
        Review? Earlier => earlier.LastOrDefault(r => r.Review is not null)?.Review;
        internal string? Family => Earlier?.Family;
        internal string[] Avoid => Earlier is { } reader ? [maker, reader.Session] : [maker];
        internal bool Accepts(string? session) => !string.IsNullOrWhiteSpace(session) &&
            session != maker && earlier.All(r => r.Review?.Session != session);
    }

    static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    static (string Brief, string Hash) Inputs(Job job, Check check, string[] avoid)
    {
        var candidate = job.Candidate!;
        var outcomes = candidate.Checks.Where(c => c.Run is not null).Select(c =>
            job.Programs.TryGetValue(c.Name, out var result) ? $"{c.Name}: {result.State} {result.Reason}" : $"{c.Name}: pending");
        var brief = $"""
            Read {candidate.Commit} against {candidate.Head} in this read-only proof.
            Role: {check.Role}. Requirement: {check.Name}. Scope: {check.Scope}.
            Task: {job.Source.Brief}
            {Submission.Dependencies(job.Source.Coverage, job.Source.Affected ?? [job.Source.Repository])}
            Program checks:
            {string.Join('\n', outcomes)}
            Call hand_back with result set to JSON text containing verdict ("pass" or "fix")
            and findings (a string, required and nonblank for a fix). Do not change files.
            """;
        return (brief, Digest(JsonSerializer.Serialize(new { brief, avoid, candidate.Checks }, Wire)));
    }

    /// <summary>What one reader's report proves on its own, for a project's requirement and for plain work alike: the run that
    /// handed back exited cleanly and uninterrupted, says which model of which family read, the reader is acceptable and of another
    /// family unless it fell back, and its result is a verdict. Otherwise the reason it proves nothing.</summary>
    public static ((string Verdict, string Findings) Verdict, ReaderCompletion Reader, string? Miss) Judge(
        ReadReport report, Func<string?, bool> accepts, string? earlier)
    {
        static ((string, string), ReaderCompletion, string?) No(string why) => (default, null!, why);
        if (report.Reader is { Unclean: true }) return No("The reader did not exit cleanly.");
        if (report.Reader is { Interrupted: true }) return No("The reading turn was interrupted.");
        if (report.Reason is not null) return No(report.Reason);
        if (report.Reader is not { Run: > 0, Turn: > 0, HandedBack: true, Exit: not null } reader) return No("Incomplete reading.");
        if (string.IsNullOrWhiteSpace(reader.Revision)) return No("Missing reader configuration revision.");
        if (!accepts(report.Session) ||
            string.IsNullOrWhiteSpace(reader.Model) || string.IsNullOrWhiteSpace(reader.Provider) ||
            string.IsNullOrWhiteSpace(reader.Family) || reader.Family == earlier && !reader.Fallback)
            return No("The reader, model or family did not satisfy the reading.");
        return VerdictOf(report.Result) is { } verdict ? (verdict, reader, null) : No("Missing or invalid verdict.");
    }

    public static (string Verdict, string Findings)? VerdictOf(string? text)
    {
        if (text is null) return null;
        try
        {
            var value = JsonElement.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (value.ValueKind == JsonValueKind.Object &&
                value.TryGetProperty("verdict", out var v) && v.ValueKind == JsonValueKind.String &&
                v.GetString() is string verdict && verdict is "pass" or "fix" &&
                value.TryGetProperty("findings", out var f) && f.ValueKind == JsonValueKind.String &&
                f.GetString() is string findings && (verdict == "pass" || !string.IsNullOrWhiteSpace(findings)))
                return (verdict, findings);
        }
        // Parse can reject the input text and GetString decodes escaped UTF-16 lazily.
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException) { }
        return null;
    }

    async Task<Requirement> ReadAsync(Job job, CopyLease proof, Requirement pending, Readers readers, CancellationToken ct)
    {
        Task<Inspection> Inspect() => OwedAsync(job, CopiesService.Inspect, _ =>
            copies.InspectAsync(proof.Id, job.Candidate!.Head, writes.Deadline, ct), ct);
        Task<Requirement> Miss(string reason) =>
            ResultAsync(job, pending with { State = "notRun", Interrupted = true, Reason = reason });

        var before = await Inspect();
        if (!before.Clean || before.Patch is null) return await Miss(before.Reason ?? "Unverified proof.");
        var earlier = readers.Family;
        var (brief, hash) = Inputs(job, pending.Check, readers.Avoid);
        pending = pending with { Inputs = hash };
        var patch = Digest(before.Patch);
        var replay = job.Candidate!.Replay;
        if (replay is not null && before.PatchId is { Length: > 0 } id &&
            replay.FirstOrDefault(r => r.Check == pending.Check && r.Review?.PatchId == id) is { Review: { } review } carried &&
            review.Revision == revision && readers.Accepts(review.Session) &&
            (review.Family != earlier || review.Fallback))
            return await ReuseAsync(job, carried, "samePatch", ct);
        if (replay is null && revision is { } current && evidence.TryGetValue(KeyOf(job.Id, pending, current, patch), out var known) &&
            readers.Accepts(known.Review?.Session))
            return await ReuseAsync(job, known, "sameReading", ct);
        var request = new ReadingRequest(pending.Check, proof, brief + "\n\n" + before.Patch, readers.Avoid,
            writes.Clock.GetUtcNow().AddMinutes(pending.Check.Minutes));
        var reply = job.Readers[proof.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await RecordAsync(job, Checked, pending with { State = "running" }, until: ct);
        await RecordAsync(job, Reading, request, proof.Id, ct);
        // Work owns the session through its exit, even if a stop beats the start answer.
        var report = await reply.Task.WaitAsync(closing.Token);
        ct.ThrowIfCancellationRequested();
        var after = await Inspect();
        if (!after.Clean || after.Patch != before.Patch) return await Miss(after.Reason ?? "The proof changed.");
        if (report.Expired) return await ResultAsync(job, pending with { State = "notRun", Reason = report.Reason });
        var (verdict, reader, miss) = Judge(report, readers.Accepts, earlier);
        if (miss is not null) return await Miss(miss);
        var verdictBy = new Review(report.Session, reader.Provider!, reader.Model!, reader.Effort, reader.Family!,
            reader.Fallback, reader.Revision!, patch, verdict.Verdict, verdict.Findings, before.PatchId);
        var result = pending with { State = verdict.Verdict == "pass" ? "passed" : "failed", Review = verdictBy };
        await RecordAsync(job, Checked, result, until: ct);
        return result;
    }
}
