using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Runtime.Protocol;
using static Daoris.Delivery.DeliveryProtocol;

namespace Daoris.Delivery;

/// <summary>A reading to staff. `Avoid` names the sessions whose makers the reader avoids, in order: the authors, the latest first, then the earlier reader.</summary>
public sealed record ReadingRequest(Check Check, CopyLease Copy, string Brief, IReadOnlyList<string> Avoid, DateTimeOffset Deadline)
{
    /// <summary>The submission's own account of its brief, returned as it was given.</summary>
    public string? Sources { get; init; }
}

public sealed partial class DeliveryService
{
    // A reader avoids the authors' makers first, then the earlier reader's. Only the runtime knows
    // the family a session's model belongs to, so the request names sessions and the runtime marks a fall-back.
    sealed class Readers(Submission source, List<Requirement> earlier)
    {
        readonly string[] authors = [.. new[] { source.Session }.Union(source.Authors ?? [])];
        Review? Earlier => earlier.LastOrDefault(r => r.Review is not null)?.Review;
        internal string? Family => Earlier?.Family;
        internal string[] Avoid => Earlier is { } reader ? [.. authors, reader.Session] : authors;
        internal bool Accepts(string? session) => !string.IsNullOrWhiteSpace(session) &&
            !authors.Contains(session) && earlier.All(r => r.Review?.Session != session);
    }

    /// <summary>How a reader takes the request it judges by, a project's and plain work's alike.</summary>
    public const string RequestOrder = "The request runs oldest first and its last change wins. A name in brackets says whose words follow;"
        + " words under no name are the person's.";

    static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    static (string Brief, string Hash) Inputs(Job job, Check check, string[] avoid)
    {
        var candidate = job.Candidate!;
        var outcomes = candidate.Checks.Where(c => c.Run is not null).Select(c =>
            job.Programs.TryGetValue(c.Name, out var result) ? $"{c.Name}: {result.State} {result.Reason}" : $"{c.Name}: pending");
        var brief = $"""
            Read {candidate.Commit} against {candidate.Head} in this read-only proof.
            Role: {check.Role}. Requirement: {check.Name}. Scope: {check.Scope}.
            {RequestOrder}
            Request:
            {job.Source.Brief}

            {Submission.Dependencies(job.Source.Coverage, job.Source.Affected ?? [job.Source.Repository])}
            Program checks:
            {string.Join('\n', outcomes)}
            {(LeftOutOf(candidate) is { } left ? left + "\n" : "")}Call hand_back with result set to JSON text containing verdict ("pass" or "fix")
            and findings (a string, required and nonblank for a fix). Do not change files.
            """;
        // What a verdict stands on: the request, what it may touch, who must not judge it and the rules. The evidence key adds the commit,
        // the requirement and the patch. How far the programs or the dependency scan had come, or where the line stood, only informs the reader.
        return (brief, Digest(JsonSerializer.Serialize(new { job.Source.Brief, job.Source.Affected, avoid, candidate.Checks }, Wire)));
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
            writes.Clock.GetUtcNow().AddMinutes(pending.Check.Minutes)) { Sources = job.Source.Sources };
        var reply = job.Readers[proof.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await RecordAsync(job, Checked, pending with { State = "running" }, until: ct);
        await RecordAsync(job, Reading, request, proof.Id, ct);
        // Work owns the session through its exit, even if a stop beats the start answer.
        var report = await reply.Task.WaitAsync(closing.Token);
        ct.ThrowIfCancellationRequested();
        var after = await Inspect();
        if (!after.Clean || after.Patch != before.Patch) return await Miss(after.Reason ?? "The proof changed.");
        if (report.Expired) return await ResultAsync(job, pending with { State = "notRun", Reason = report.Reason });
        var (verdict, reader, miss) = report.Judge(readers.Accepts, earlier);
        if (miss is not null) return await Miss(miss);
        var verdictBy = new Review(report.Session, reader.Provider!, reader.Model!, reader.Effort, reader.Family!,
            reader.Fallback, reader.Revision!, patch, verdict.Verdict, verdict.Findings, before.PatchId);
        var result = pending with { State = verdict.Verdict == "pass" ? "passed" : "failed", Review = verdictBy };
        await RecordAsync(job, Checked, result, until: ct);
        return result;
    }
}
