using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Copies;

// Live values travel beside a single take or answer. The record holds only the reference.
sealed class Attachment<T>(T value) : IDisposable
{
    public T Value => value;
    public void Dispose() { }
}

/// <summary>The main checkout's absolute Hal path, the task and a local branch name.</summary>
public sealed record CopyRequest(string Repository, string Task, string Branch, bool Detached = false);
public sealed record CandidateSource(string Commit, string Tree, string Head, string? Declaration);
public sealed record CopyLease(string Id, string Repository, string Task, string Path, string? Branch, string Source, string Commit);
public sealed record CopyUsage(long Bytes, long Budget)
{
    public IReadOnlyList<CopyReturn> Returns { get; init; } = [];
}
public sealed record Inspection(bool Clean, string? Patch, string? Reason, string? PatchId = null);
public sealed record LandResult(string State, string Head, string Commit, string Tree, string[] Paths, string? Reason = null,
    bool Resolved = false, string? Proof = null);
public sealed record CopyReturn(string Id, string? Save, IReadOnlyList<string> AtRisk, string? Pending = null);
public sealed class CopyRefusedException(string reason) : Exception(reason);

/// <summary>Creation keys identify attempts across restarts. A return names only the occupant.
/// It releases the caller even when Copies still owes cleanup.</summary>
public sealed class CopyClient(Handle caller)
{
    public Task<CopyLease> TakeAsync(CopyRequest ask, string key, DateTimeOffset by, CancellationToken until) =>
        Call<CopyLease>(TakeRequest(ask, by, key), until);

    public static Message TakeRequest(CopyRequest ask, DateTimeOffset by, string? key = null) =>
        Request(CopiesService.Take, ask.Task, ask, key, by);

    public Task<CandidateSource> CandidateAsync(CopyRequest ask, string line, string key, DateTimeOffset by, CancellationToken until) =>
        Call<CandidateSource>(Request(CopiesService.Candidate, ask.Task, new { ask.Repository, ask.Task, ask.Branch, line }, key, by), until);

    public Task<CopyLease> ProofAsync(CopyRequest ask, string commit, string key, DateTimeOffset by, CancellationToken until) =>
        Call<CopyLease>(Request(CopiesService.Proof, ask.Task, new { ask.Repository, ask.Task, ask.Branch, commit }, key, by), until);

    public Task<Inspection> InspectAsync(string id, string head, DateTimeOffset by, CancellationToken until) =>
        Call<Inspection>(Request(CopiesService.Inspect, id, new { head }, null, by), until);

    public Task<CopyPage> BrowseAsync(BrowseRequest ask, DateTimeOffset by, CancellationToken until) =>
        Call<CopyPage>(Request(CopiesService.Browse, ask.Lease ?? ask.Folder, ask, null, by), until);

    public async Task<string> BlobAsync(string folder, byte[] bytes, DateTimeOffset by, CancellationToken until)
    {
        try { return await Call<string>(Request(CopiesService.Blob, folder, new { }, null, by), until, new Attachment<byte[]>(bytes)); }
        catch (CopyRefusedException error) { throw new IOException(error.Message, error); }
    }

    public Task<LandResult> PrepareAsync(string id, string commit, string head, MergeRules rules, string key, DateTimeOffset by, CancellationToken until) =>
        Call<LandResult>(Request(CopiesService.Prepare, id, new { commit, head, rules }, key, by), until);

    public Task<LandResult> LandedAsync(string id, string commit, string head, string key, DateTimeOffset by, CancellationToken until) =>
        Call<LandResult>(Request(CopiesService.Landed, id, new { commit, head }, key, by), until);

    public Task<JsonElement> SettledAsync(string id, DateTimeOffset by, CancellationToken until) =>
        Call<JsonElement>(Request(CopiesService.Settled, id, new { }, null, by), until);

    /// <summary>The first answer releases the occupant before cleanup. Another call reports
    /// the last outcome and starts a new attempt if cleanup remains pending.</summary>
    public Task<CopyReturn> ReturnAsync(string id, DateTimeOffset by, CancellationToken until, string? key = null) =>
        Call<CopyReturn>(ReturnRequest(id, by, key), until);

    /// <summary>Send this directly to receive the answer in the caller's usual read loop.</summary>
    public static Message ReturnRequest(string id, DateTimeOffset by, string? key = null) =>
        Request(CopiesService.Return, id, new { id }, key, by);

    public Task<CopyUsage> UsageAsync(DateTimeOffset by, CancellationToken until) =>
        Call<CopyUsage>(Request(CopiesService.Usage, "copies", new { }, null, by), until);

    public static bool IsProjectName(string name) =>
        name is not ("" or "." or "..") && name.IndexOfAny(['/', '\\', ':']) < 0 && !name.Any(char.IsControl);

    /// <summary>Find or start the named repository in the requesting workspace.</summary>
    public async Task<string> InitAsync(string workspace, string repository, string declaration, DateTimeOffset by, CancellationToken until)
    {
        var answer = await caller.CallAsync(InitRequest(workspace, repository, declaration, by), cancel: until);
        answer.Attachment?.Dispose();
        if (answer.Reply?.Message is { Kind: CopiesService.Done, Text: { } folder }) return folder;
        until.ThrowIfCancellationRequested();
        throw new CopyRefusedException(answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "Copies did not answer");
    }

    public static Message InitRequest(string workspace, string repository, string declaration, DateTimeOffset by) =>
        new(CopiesService.Init, repository) { Request = true, Deadline = by, Text = workspace, Body = declaration };

    static Message Request(string kind, string subject, object body, string? key, DateTimeOffset by) => new(kind, subject)
    {
        Request = true, Deadline = by, Key = key is null ? null : $"{kind}/{key}",
        Body = JsonSerializer.Serialize(body, JsonSerializerOptions.Web),
    };

    async Task<T> Call<T>(Message request, CancellationToken until, IDisposable? input = null)
    {
        var answer = await caller.CallAsync(request, input, cancel: until);
        using var attachment = answer.Attachment;
        // A committed handoff belongs to the caller even if its token fired on the way back.
        if (answer.Reply?.Message is { Kind: CopiesService.Done } reply &&
            (request.Kind is CopiesService.Take or CopiesService.Proof || !until.IsCancellationRequested))
        {
            if (request.Kind == CopiesService.Browse)
                return attachment is Attachment<T> page ? page.Value : throw new CopyRefusedException("The live page is unavailable.");
            return JsonSerializer.Deserialize<T>(reply.Body, JsonSerializerOptions.Web)!;
        }
        until.ThrowIfCancellationRequested();
        throw new CopyRefusedException(answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "Copies did not answer");
    }
}
