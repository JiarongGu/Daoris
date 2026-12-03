using System.Text.Json.Serialization;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>Change is the patch id of the candidate against the line: what it adds, whatever line it was built on.</summary>
public sealed record Candidate(string Commit, string Tree, string Change);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Step { Prove, Land, Red, Done, Stopped }

/// <summary>What a landing waits on, since when and until when. On is a code: `requirement:&lt;name&gt;`, `code`, `lease`,
/// `conflict`, `git`, `push`, `route` or `fault`.</summary>
public sealed record Waiting(Step Step, string On, DateTimeOffset Since, DateTimeOffset? Deadline, string? NextAct);

public interface IDelivery
{
    /// <summary>The line the repository declares: the one the session's copy is taken on, and its commits land on. Refused where the declaration is.</summary>
    string LineOf(RepoId repo);
    /// <summary>The session's commit: the only way a candidate arrives. The first writes the landing's `Land`; the same commit again is the one there is. The session's id is the landing's name, the branch and the copy's holder.</summary>
    Task LandAsync(SessionId session, RepoId repo, string commit, CancellationToken ct);
    /// <summary>Ends the landing; a session that never committed has none, and nothing happens. Delivery never takes or returns the session's copy (a proof copy of its own, it takes and returns itself).</summary>
    Task StopAsync(SessionId session, string reason, CancellationToken ct);
    /// <summary>Pure over the landing's facts and the repository's declaration.</summary>
    Waiting Judge(SessionId session);
    /// <summary>The landing's facts so far, then each new one, until cancelled.</summary>
    IAsyncEnumerable<LandingFact> Watch(SessionId session, CancellationToken ct);
    /// <summary>Acts once at each open landing where code is the waited party, or appends why it could not: the start's look. After it a landing is acted on
    /// when something wakes it (a candidate, a holder's answer, a bus timer, a stop).</summary>
    Task LookAsync(CancellationToken ct);
    /// <summary>The builder's `run_check`: a check the line declares, by name, run in the path the session passes (its copy) with its declared command, ended at the timeout. It writes nothing of the landing.</summary>
    Task<Ran> CheckAsync(SessionId session, RepoId repo, string copyPath, string name, TimeSpan timeout, CancellationToken ct);
    /// <summary>Kind `landing` (09-rows.md).</summary>
    IRowSource Rows { get; }
}
