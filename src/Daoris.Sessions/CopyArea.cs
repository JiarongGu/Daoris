using Daoris.Kernel;

namespace Daoris.Sessions;

/// <summary>The work area of a session as its copy: what a word of an act names inside the copy by the one place classifier (links and junctions followed afresh at each question), the same Daoris's own tools read their paths with.</summary>
public sealed class CopyArea : IWorkArea
{
    public string? Inside(string word, string? cwd, string? root, bool rootCounts) => Patterns.Inside(word, cwd, root, rootCounts);
}
