using Daoris.Copies;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record PlanTask(string Id, long Version, string Title, Words State, IReadOnlyList<BoardBlocker> Blockers, int Depth);
public sealed record PaneIndex(IReadOnlyList<PlanTask> Tasks, IReadOnlyList<PlanStep> Steps,
    IReadOnlyList<SessionArtifact> Artifacts, int? Next, string Stamp);

/// <summary>Bind a read to the selected transcript before leaving the watch lock.
/// Only the index crosses the bridge. Full results and patches open by their recorded sequence.</summary>
public sealed record PaneView(PressReply? Reply = null, BrowseRequest? Browse = null, DateTimeOffset? Observed = null)
{
    internal static PressReply Plan(IReadOnlyDictionary<string, Row> rows, Row? root, IReadOnlyList<PlanStep> steps,
        long version, string? expected)
    {
        var plan = new List<PlanTask>();
        void Add(Row item, int depth)
        {
            var waits = item.Task!.Blockers.Where(b => b.Target is { } id && rows.ContainsKey(id));
            plan.Add(new(item.Id, item.Version, item.Text!, item.State!, [.. waits], depth));
            foreach (var child in item.Children) Add(rows[child], depth + 1);
        }
        if (root is not null) Add(root, 0);
        var stamp = $"plan/{version}/" + string.Join('/', plan.Select(t => t.Version));
        return expected is not null && expected != stamp ? PressReply.Denied("inspect.stalePlan")
            : new(Index: new(plan, steps, [], null, stamp));
    }

    internal static PressReply Index(SessionOutputs outputs, CopyRead read)
    {
        var stamp = $"artifacts/{outputs.ArtifactVersion}";
        if (read.Offset < 0 || read.Offset > outputs.Count || read.Stamp is not null && read.Stamp != stamp)
            return PressReply.Denied("inspect.staleIndex");
        var end = (int)Math.Min(outputs.Count, read.Offset + 50);
        List<SessionArtifact> items = [];
        for (var i = (int)read.Offset; i < end; i++)
        {
            var a = outputs[i];
            items.Add(a with { Text = a.Text is { Length: > 140 } text ? text[..(char.IsHighSurrogate(text[139]) ? 139 : 140)] : a.Text });
        }
        return new(Index: new([], [], items, end < outputs.Count ? end : null, stamp));
    }

    public static PressReply Project(CopyPage page, DateTimeOffset? observed = null) =>
        page.Issue is { } issue ? PressReply.Denied($"inspect.{issue}", page.Reason)
        : new(Page: page, Warning: page.Modified > observed ? new("inspect.newer") : null);

    internal static PaneView Artifact(SessionArtifact? artifact, CopyRead read, string? home)
    {
        if (artifact?.Kept is { } path && home is not null && artifact.Blob is { } blob)
            return new(Browse: new(home, null, null, null, read with { Path = path }, blob));
        if (artifact?.NotKept is { } reason) return new(PressReply.Denied("inspect.notKept", reason));
        var offset = read.Offset;
        if (artifact is not { Kept: null, Text: { } text } || offset < 0 || offset > text.Length)
            return new(PressReply.Denied("inspect.missing"));
        var end = (int)Math.Min(text.Length, offset + 65536);
        if (end < text.Length && char.IsHighSurrogate(text[end - 1])) end--;
        return new(Reply: new(Page: new(Text: text[(int)offset..end], Next: end < text.Length ? end : null)));
    }
}
