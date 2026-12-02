using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>The answer until the work unit is wired in: nobody holds a role and the owner is never asked.</summary>
public sealed class NobodyAnswers : IAnswerers
{
    public Task<string?> AskAsync(RunId run, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null) => Task.FromResult<string?>(null);
    public Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct) => throw new InvalidOperationException("nobody was asked");
    public Task TakeAsync(RunId run, string question, CancellationToken ct) => Task.CompletedTask;
    public string? Reviewer(RepoId repo, string line, IReadOnlyList<string> paths) => null;
    public bool Allows(RunId run, string vendor) => true;
}
