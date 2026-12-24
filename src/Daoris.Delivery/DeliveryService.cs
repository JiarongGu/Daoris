using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Delivery.DeliveryProtocol;

namespace Daoris.Delivery;

public sealed record Submission(string Repository, string Folder, string Branch, string Line, string Session, string Lease,
    string? Brief = null, IReadOnlyList<string>? Affected = null, DependencyCoverage Coverage = default, string? Expected = null)
{
    /// <summary>Where each part of the brief came from, as whoever wrote it accounts for it. Delivery passes it on with a reading and reads nothing in it.</summary>
    public string? Sources { get; init; }
    /// <summary>When the request's words were last given. The attempts at one wording never count against the next.</summary>
    public long Asked { get; init; }
    /// <summary>Every session that wrote on what is submitted, the latest first. None of them can judge it.</summary>
    public IReadOnlyList<string>? Authors { get; init; }
    /// <summary>The files the writer handed back with its words. One Git does not track was given to the person, not forgotten.</summary>
    public IReadOnlyList<string>? Named { get; init; }

    public static string Dependencies(DependencyCoverage coverage, IReadOnlyList<string> affected)
    {
        var status = coverage switch
        {
            (true, { } reason) => $"stale ({reason})",
            (false, { } reason) => $"not analysed ({reason})",
            (false, _) => "not analysed",
            _ => affected.Count == 1 ? "analysed, none found" : "analysed",
        };
        return $"Dependency coverage: {status}\nAffected repositories: {string.Join(", ", affected)}";
    }
}
/// <summary>The candidate as Delivery took it up, with the rules its merge and its attempts go by.</summary>
sealed record Selection(string Commit, string Tree, string Head, Check[] Checks, int Tries, string? Land, MergeRules Rules,
    Requirement[]? Replay = null, bool Disabled = false, bool Merged = false) : Candidate(Commit, Tree, Head, Checks, Land, Disabled, Merged)
{
    /// <summary>Files the writer left untracked in its checkout after it was told of them. They are no part of the candidate.</summary>
    public IReadOnlyList<string>? Untracked { get; init; }
}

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

    sealed class Job(string id, long claim, Submission source, int attempt, string[] told)
    {
        internal readonly string Id = id;
        internal readonly long Claim = claim;
        internal readonly Submission Source = source;
        internal readonly int Attempt = attempt;
        /// <summary>The untracked files its writer was already told of. Leaving them again is its decision.</summary>
        internal readonly string[] Told = told;
        internal readonly CancellationTokenSource Stop = new();
        internal Selection? Candidate;
        internal long PinSequence;
        internal LandingProof? Landing;
        internal string? LandGroup;
        internal string? LandCall;
        internal IDisposable? Destination;
        internal readonly Dictionary<string, Proof> Proofs = [];
        internal readonly ConcurrentDictionary<string, Requirement> Programs = [];
        internal readonly ConcurrentDictionary<string, TaskCompletionSource<ReadReport>> Readers = [];
        internal readonly Dictionary<string, int> Retries = [];

        // autoLand only lands without a press. Only a person's land press carries
        // the commit it saw, so a pressed pin is never disabled and names no hold.
        internal bool Disabled(Declaration rules) => rules.Disabled && Source.Expected is null;

        internal void RecordProgram(Requirement result)
        {
            if (result.Check.Run is not null) Programs[result.Check.Name] = result;
        }

        internal void Pin(Selection candidate, long seq)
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
    readonly Func<string, string?>? nativeSite;
    readonly CancellationTokenSource closing = new();
    readonly Dictionary<long, Job> jobs = [];
    readonly Dictionary<string, (long Asked, int Count)> failures = [];
    readonly Dictionary<string, (long Asked, string[] Files)> told = [];
    readonly HashSet<long> accepted = [];
    readonly HashSet<long> withdrawn = [];
    readonly HashSet<string> sentCopies = [];
    readonly record struct EvidenceKey(string Task, string Commit, string Tree, Check Check, string? Inputs, string? Revision, string? Patch);
    static EvidenceKey KeyOf(string task, Requirement r, string? revision = null, string? patch = null) =>
        new(task, r.Commit, r.Tree, r.Check, r.Inputs, revision, patch);
    readonly ConcurrentDictionary<EvidenceKey, Requirement> evidence = [];
    volatile string? revision;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;
    Handle Handle => writes.Handle;

    DeliveryService(RecordWrites writes, Func<string, string?>? nativeSite)
    {
        this.writes = writes;
        this.nativeSite = nativeSite;
        copies = new(Handle);
        hal = new(Handle);
        programs = new(writes, closing, acknowledgeExitFirst: true);
    }

    public static async Task<DeliveryService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock,
        CancellationToken until, Func<string, string?>? nativeSite = null)
    {
        var service = new DeliveryService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), nativeSite);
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
            var source = Read<Submission>();
            var (past, heard) = (failures.GetValueOrDefault(id), told.GetValueOrDefault(id));
            var opened = jobs[claim] = new(id, claim, source, past.Asked == source.Asked ? past.Count + 1 : 1,
                heard.Asked == source.Asked ? heard.Files ?? [] : []);
            if (withdrawn.Remove(claim)) opened.Stop.Cancel();
            if (!replay) programs.Track(CarryAsync(opened));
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
                job.Pin(Read<Selection>(), row.Seq);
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
                    job.RecordProgram(result);
                }
                // Only what ran is evidence for a later submission. A program that failed may have met the machine or chance, so its failure answers for
                // its own submission alone (Proof.Result). A reader's findings are its judgement of this very patch and stand as a pass does.
                if (result.CarriedTo is null && !result.Interrupted && !job.Stop.IsCancellationRequested
                    && (result.State == "passed" && result.Output is not null || result.Review is not null))
                    evidence[KeyOf(id, result, result.Review?.Revision, result.Review?.Patch)] = result;
                break;
            case Finished:
                // The tries bound what goes on by itself. Once an outcome leaves the task with someone, what they send on starts at the first again.
                // An interrupted check says nothing either way.
                if (message.Body == "fix") failures[id] = (job.Source.Asked, job.Attempt);
                else if (message.Body != "stopped") failures.Remove(id);
                if (message.Attrs[LeftUntracked] is Value.Text names) told[id] = (job.Source.Asked, [.. job.Told.Union(JsonSerializer.Deserialize<string[]>(names.V, Wire)!)]);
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
                programs.Track(CarryAsync(job));
            await programs.SuperviseAsync(async read =>
            {
                using var attachment = read.Attachment;
                if (read.Receipt == 0) Fold(read.Message, false);
                else await AcceptAsync(read);
            });
        }
        finally
        {
            foreach (var job in jobs.Values) job.Stop.Dispose();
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
