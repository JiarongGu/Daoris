using System.Text.Json.Serialization;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>Change is the patch id of the candidate against the line: what it adds, whatever line it was built on.</summary>
public sealed record Candidate(string Commit, string Tree, string Change);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Step { Build, Prove, Land, Return, Done, Stopped }

/// <summary>What a run waits on, since when and until when. On is a code: `builder`, `requirement:&lt;name&gt;`, `code`, `lease`,
/// `conflict`, `git`, `push`, `route` or `fault`.</summary>
public sealed record Waiting(Step Step, string On, DateTimeOffset Since, DateTimeOffset? Deadline, string? NextAct);

public interface IDelivery
{
    /// <summary>Takes a copy (waiting in Copies' queue) on the declared line, then opens the session's landing, named by the session's id, which is also the branch and the copy's holder; so a start heard again
    /// (a host that ended between this and the line it starts) is the one there is, and no second copy is taken.</summary>
    Task StartAsync(SessionId session, RepoId repo, CancellationToken ct);
    /// <summary>The builder's commit: the only way a candidate arrives.</summary>
    Task SubmitAsync(SessionId run, string commit, CancellationToken ct);
    /// <summary>Ends the run and has its copy saved and freed.</summary>
    Task StopAsync(SessionId run, string reason, CancellationToken ct);
    /// <summary>Pure over the run's facts and the repository's declaration.</summary>
    Waiting Judge(SessionId run);
    /// <summary>The run's facts so far, then each new one, until cancelled.</summary>
    IAsyncEnumerable<RunFact> Watch(SessionId run, CancellationToken ct);
    /// <summary>Acts once at each open run where code is the waited party, or appends why it could not: the start's look. After it a run is acted on
    /// when something wakes it (a candidate, a holder's answer, a bus timer, a stop).</summary>
    Task LookAsync(CancellationToken ct);
    /// <summary>The builder's `run_check`: a check the line declares, by name, run in the run's copy with its declared command, ended at the timeout.</summary>
    Task<Ran> CheckAsync(SessionId run, string name, TimeSpan timeout, CancellationToken ct);
    /// <summary>Kind `run` (09-rows.md).</summary>
    IRowSource Rows { get; }
}
