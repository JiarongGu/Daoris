using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>The main checkout's absolute Hal path, the task and a local branch name.</summary>
public sealed record CopyRequest(string Repository, string Task, string Branch);
public sealed record CopyLease(string Id, string Repository, string Task, string Path, string? Branch, string Source, string Commit);
public sealed record CopyUsage(long Bytes, long Budget);
public sealed record CopyReturn(string Id, string? Save, string[] AtRisk, string? Pending = null);
public sealed class CopyRefusedException(string reason) : Exception(reason);

/// <summary>Creation keys identify attempts across restarts. A return names only the occupant.
/// It releases the caller even when Copies still owes cleanup.</summary>
public sealed class CopyClient(Handle caller)
{
    public Task<CopyLease> TakeAsync(CopyRequest ask, string key, DateTimeOffset by, CancellationToken until) =>
        Call<CopyLease>(CopiesService.Take, ask.Task, ask, key, by, until);

    public Task<CopyLease> ProofAsync(CopyRequest ask, string commit, string key, DateTimeOffset by, CancellationToken until) =>
        Call<CopyLease>(CopiesService.Proof, ask.Task, new { ask.Repository, ask.Task, ask.Branch, commit }, key, by, until);

    /// <summary>The first answer releases the occupant before cleanup. Another call reports
    /// the last outcome and starts a new attempt if cleanup remains pending.</summary>
    public Task<CopyReturn> ReturnAsync(string id, DateTimeOffset by, CancellationToken until) =>
        Call<CopyReturn>(CopiesService.Return, id, new { id }, null, by, until);

    public Task<CopyUsage> UsageAsync(DateTimeOffset by, CancellationToken until) =>
        Call<CopyUsage>(CopiesService.Usage, "copies", new { }, null, by, until);

    async Task<T> Call<T>(string kind, string subject, object body, string? key, DateTimeOffset by, CancellationToken until)
    {
        var answer = await caller.CallAsync(new(kind, subject)
        {
            Request = true, Deadline = by, Key = key is null ? null : $"{kind}/{key}",
            Body = JsonSerializer.Serialize(body, JsonSerializerOptions.Web),
        }, cancel: until);
        answer.Attachment?.Dispose();
        // A committed handoff belongs to the caller even if its token fired on the way back.
        if (answer.Reply?.Message is { Kind: CopiesService.Done } reply &&
            (kind is CopiesService.Take or CopiesService.Proof || !until.IsCancellationRequested))
            return JsonSerializer.Deserialize<T>(reply.Body, JsonSerializerOptions.Web)!;
        until.ThrowIfCancellationRequested();
        throw new CopyRefusedException(answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "Copies did not answer");
    }
}
