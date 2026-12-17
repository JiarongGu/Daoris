using Daoris.Copies;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record PlanTask(string Id, string Title, Words State, Words? Wait, int Depth);
public sealed record PaneIndex(IReadOnlyList<PlanTask> Tasks, IReadOnlyList<PlanStep> Steps,
    IReadOnlyList<SessionArtifact> Artifacts, int? Next, string Stamp);

/// <summary>Bind a read to the selected transcript before leaving the watch lock.
/// Only the index crosses the bridge. Full results and patches open by their recorded sequence.</summary>
public sealed record PaneView(SessionFact.Requested Source, string? Destination, IReadOnlyList<PlanTask> Tasks,
    IReadOnlyList<PlanStep> Steps, IReadOnlyList<SessionArtifact> Artifacts)
{
    public PressReply Index(int start, string? expected = null)
    {
        var stamp = $"{Artifacts.Count}/{Artifacts.Select(a => a.Seq).DefaultIfEmpty().Max()}";
        if (start < 0 || start > Artifacts.Count || expected is not null && expected != stamp)
            return PressReply.Denied("views.stale");
        var end = Math.Min(Artifacts.Count, start + 50);
        var items = Artifacts.Skip(start).Take(end - start).Select(a => a with
        {
            Text = a.Text is { Length: > 140 } text ? text[..(char.IsHighSurrogate(text[139]) ? 139 : 140)] : a.Text,
        });
        return new(Index: new(Tasks, Steps, [.. items], end < Artifacts.Count ? end : null, stamp));
    }

    public static PressReply Project(CopyPage page, DateTimeOffset? observed = null) =>
        page.Issue is { } issue ? PressReply.Denied($"inspect.{issue}", page.Reason)
        : new(Page: page, Warning: page.Modified > observed ? new("inspect.newer") : null);

    public PressReply Recorded(SessionArtifact artifact, long offset)
    {
        if (artifact.NotKept is { } reason) return PressReply.Denied("inspect.notKept", reason);
        if (artifact.Text is not { } text || offset < 0 || offset > text.Length) return PressReply.Denied("inspect.missing");
        var end = (int)Math.Min(text.Length, offset + 65536);
        if (end < text.Length && char.IsHighSurrogate(text[end - 1])) end--;
        return new(Page: new(Text: text[(int)offset..end], Next: end < text.Length ? end : null));
    }
}
