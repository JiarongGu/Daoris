using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Delivery;

public sealed record Submission(string Repository, string Folder, string Branch, string Line, string Session, string Lease,
    string? Brief = null, IReadOnlyList<string>? Affected = null, string Coverage = "not analysed")
{
    public static string Dependencies(string coverage, IReadOnlyList<string> affected)
    {
        var status = coverage == "analysed" && affected.Count == 1 ? "analysed, none found" : coverage;
        return $"Dependency coverage: {status}\nAffected repositories: {string.Join(", ", affected)}";
    }
}
public sealed record Candidate(string Commit, string Tree, string Head, Check[] Checks, int Tries, string? Land, MergeRules Rules,
    Requirement[]? Replay = null);
public sealed record LandingProof(string State, string Line, string Commit, string Head, string Tree, string[] Paths,
    string? Reason = null);
public sealed record Requirement(string Commit, string Tree, Check Check, string State, string? Reason = null,
    string? Output = null, bool Interrupted = false, Review? Review = null, string? Inputs = null, int Round = 1);

/// <summary>Accept Work's hand-back and follow the resulting facts. No service call,
/// admission wait, program or cleanup runs on the reader.</summary>
public sealed partial class DeliveryService
{
    // The first proof follows the pin. Each replacement follows the pending
    // fact committed after returning its predecessor.
    sealed class Proof(long after, int round = 1)
    {
        internal readonly long After = after;
        internal readonly int Round = round;
        internal bool Reading;
        internal CopyLease? Lease;
        internal long? Owner;
        internal string? Group;
        internal Requirement? Result;
    }

    sealed class Job(string id, long claim, Submission source, int attempt)
    {
        internal readonly string Id = id;
        internal readonly long Claim = claim;
        internal readonly Submission Source = source;
        internal readonly int Attempt = attempt;
        internal readonly CancellationTokenSource Stop = new();
        internal Candidate? Candidate;
        internal long PinSequence;
        internal LandingProof? Landing;
        internal string? LandGroup;
        internal string? LandCall;
        internal IDisposable? Destination;
        internal readonly Dictionary<string, Proof> Proofs = [];
        internal readonly ConcurrentDictionary<string, Requirement> Programs = [];
        internal readonly ConcurrentDictionary<string, TaskCompletionSource<ReadReport>> Readers = [];
        internal readonly Dictionary<string, int> Retries = [];

        internal void Pin(Candidate candidate, long seq)
        {
            Candidate = candidate;
            PinSequence = seq;
            Proofs.Clear();
            Programs.Clear();
            foreach (var check in candidate.Checks) Proofs[check.Key] = new(seq);
        }
    }

    readonly RecordWrites writes;
    readonly CopyClient copies;
    readonly HalClient hal;
    readonly ProgramRunner programs;
    readonly string? path;
    readonly CancellationTokenSource closing = new();
    readonly Dictionary<long, Job> jobs = [];
    readonly Dictionary<string, int> failures = [];
    readonly HashSet<long> accepted = [];
    readonly HashSet<long> withdrawn = [];
    readonly HashSet<string> sentCopies = [];
    readonly record struct EvidenceKey(string Task, string Commit, string Tree, Check Check, string? Inputs, string? Revision, string? Patch);
    static EvidenceKey KeyOf(string task, Requirement r, string? revision = null, string? patch = null) =>
        new(task, r.Commit, r.Tree, r.Check, r.Inputs, revision, patch);
    readonly ConcurrentDictionary<EvidenceKey, Requirement> evidence = [];
    volatile string? revision;
    readonly Dictionary<long, Task> running = [];
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;
    Handle Handle => writes.Handle;

    DeliveryService(RecordWrites writes, string? path)
    {
        this.writes = writes;
        this.path = path;
        copies = new(Handle);
        hal = new(Handle);
        programs = new(writes, closing.Token);
    }

    public static async Task<DeliveryService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock,
        CancellationToken until, string? path = null)
    {
        var service = new DeliveryService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), path);
        const string watch = "delivery.facts";
        var through = await handle.DeclareAndJoinAsync(watch,
            [.. Member.Publications, Cancelled, ReadBack, CopiesService.Candidate, CopiesService.Proof, CopiesService.Prepare, CopiesService.Landed,
                ConfigurationService.Loaded, ConfigurationService.Changed], true, until);
        while (await handle.ReadThroughAsync(watch, through).WaitAsync(until) is { } read)
            service.Fold(read.Message, true);
        await handle.DeclareAndJoinAsync(Member.Name, Member.Served, 1, lease, startAtCommit: true, until: until);
        return service;
    }

    // Each worker owns its job. Only replay reconstructs its unfinished work.
    void Fold(Stored row, bool replay)
    {
        var message = row.Message;
        if (message.Kind is ConfigurationService.Loaded or ConfigurationService.Changed)
        {
            revision = JsonElement.Parse(message.Body).GetProperty("revision").GetString();
            return;
        }
        if (message.Kind is CopiesService.Candidate or CopiesService.Proof or CopiesService.Prepare or CopiesService.Landed)
        {
            if (replay && row.From == Handle.Consumer && message.Key is { } key)
            {
                sentCopies.Add(key);
                if (message.Kind is CopiesService.Prepare or CopiesService.Landed or CopiesService.Candidate &&
                    jobs.Values.FirstOrDefault(j => j.Landing is not null &&
                        (message.Kind == CopiesService.Candidate ? j.Id : j.Source.Lease) == message.Subject) is { } active)
                    active.LandCall = key;
            }
            return;
        }
        var id = message.Subject;
        var claim = message.Re!.Value;
        T Read<T>() => JsonSerializer.Deserialize<T>(message.Body, Wire)!;
        if (message.Kind == Opened)
        {
            accepted.Add(claim);
            var opened = jobs[claim] = new(id, claim, Read<Submission>(), failures.GetValueOrDefault(id) + 1);
            if (withdrawn.Remove(claim)) opened.Stop.Cancel();
            if (!replay) running[claim] = CarryAsync(opened);
            return;
        }
        if (!jobs.TryGetValue(claim, out var job))
        {
            // The stop can precede Opened on the watch even after the reply was sent.
            if (message.Kind == Cancelled) withdrawn.Add(claim);
            return;
        }
        switch (message.Kind)
        {
            case Cancelled:
                job.Stop.Cancel();
                break;
            case Pinned when replay:
                job.Pin(Read<Candidate>(), row.Seq);
                break;
            case Held when replay:
                var proof = job.Proofs[message.Text!];
                proof.Lease = Read<CopyLease>();
                proof.Owner = row.From;
                break;
            case Opening when replay:
                if (message.Text is null) job.LandGroup = message.Body;
                else job.Proofs[message.Text].Group = message.Body;
                break;
            case Landing when replay:
                job.Landing = Read<LandingProof>();
                break;
            case Reading when replay:
                var reading = Read<ReadingRequest>();
                job.Proofs[reading.Check.Key].Reading = true;
                job.Readers[reading.Copy.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                break;
            case ReadBack:
                job.Readers.GetValueOrDefault(message.Text!)?.TrySetResult(Read<ReadReport>());
                break;
            case Retrying when replay:
                job.Retries[message.Body] = job.Retries.GetValueOrDefault(message.Body) + 1;
                break;
            case Checked:
                var result = Read<Requirement>();
                if (replay)
                {
                    if (result.State == "pending") job.Proofs[result.Check.Key] = new(row.Seq, result.Round);
                    else job.Proofs[result.Check.Key].Result = result;
                }
                if (result.Check.Run is not null) job.Programs[result.Check.Name] = result;
                if (result.State is "passed" or "failed" && !result.Interrupted && !job.Stop.IsCancellationRequested)
                    evidence[KeyOf(id, result, result.Review?.Revision, result.Review?.Patch)] = result;
                break;
            case Finished:
                if (message.Body is "fix" or "abandoned") failures[id] = job.Attempt;
                jobs.Remove(claim);
                job.Stop.Dispose();
                break;
        }
    }

    public async Task RunAsync()
    {
        try
        {
            foreach (var job in jobs.Values.OrderByDescending(j => j.Landing?.State == "running"))
                running[job.Claim] = CarryAsync(job);
            Task<Read?>? next = null;
            while (true)
            {
                next ??= Handle.ReadAsync();
                var ready = await Task.WhenAny([next, .. running.Values]);
                if (ready != next)
                {
                    running.Remove(running.First(pair => pair.Value == ready).Key);
                    await ready;
                    continue;
                }
                if (await next is not { } read) break;
                next = null;
                using var attachment = read.Attachment;
                var message = read.Message.Message;
                if (read.Receipt == 0) Fold(read.Message, false);
                else if (read.Request) await AcceptAsync(read);
                else
                {
                    // Finish the notice before waking the writer. A rolled-back
                    // result must not put the reader of stops into the same retry.
                    await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt));
                    programs.Exited(message);
                }
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            closing.Cancel();
            try { await Task.WhenAll(running.Values); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            foreach (var job in jobs.Values) job.Stop.Dispose();
            closing.Dispose();
        }
    }

    async Task AcceptAsync(Read read)
    {
        var request = read.Message.Message;
        Submission? source = null;
        if (read.Group == Member.Name && request.Kind == Prove && request.Re is > 0 &&
            read.Sender is { Parent: null } sender && sender.Attrs["service"] == Value.Of("work"))
        {
            try { source = JsonSerializer.Deserialize<Submission>(request.Body, Wire); }
            catch (JsonException) { }
        }
        if (source is not { Folder.Length: > 0, Repository.Length: > 0, Line.Length: > 0, Branch.Length: > 0,
            Session.Length: > 0, Lease.Length: > 0 })
        {
            await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt, new(Refused, request.Subject) { Text = "Expected a task from Work." }));
            return;
        }
        var claim = request.Re!.Value;
        if (!accepted.Contains(claim) && jobs.Values.Any(job => job.Id == request.Subject))
        {
            await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt, new(Refused, request.Subject)
                { Text = "The previous submission is still active." }));
            return;
        }
        var sent = await writes.RetryAsync(() =>
        {
            using var unit = Handle.BeginUnit();
            if (!accepted.Contains(claim))
                unit.Send(new(Opened, request.Subject) { Re = claim, Body = request.Body });
            unit.Acknowledge(read.Receipt, new(Accepted, request.Subject));
            return unit.CommitAsync();
        });
        if (sent[0].Verdict == Verdict.Admitted) accepted.Add(claim);
    }
}
