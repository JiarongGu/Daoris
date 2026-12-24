using Daoris.Copies;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record PlanTask(string Id, long Version, string Title, Words State, IReadOnlyList<BoardBlocker> Blockers, int Depth);
/// <summary>One thing a conversation made, read or was answered with. Source is the transcript line it came from.</summary>
public sealed record PaneArtifact(long Seq, int Turn, DateTimeOffset At, string Kind, string Source, string? Text = null,
    string? Path = null, int? Line = null, string? Kept = null, string? NotKept = null);
/// <summary>A file handed to a conversation, its text or the file itself. Another under the same name is its next version.</summary>
public sealed record PaneMaterial(string Name, int Revision, DateTimeOffset At, string Source, string Text, KeptFile? File = null)
{
    /// <summary>On the first card in a complete batch, the length of the words that precede it in the original message.</summary>
    public int? MessageEnd { get; init; }
}
public sealed record PaneIndex(IReadOnlyList<PlanTask> Tasks, IReadOnlyList<PlanStep> Steps,
    IReadOnlyList<PaneArtifact> Artifacts, int? Next, string Stamp)
{
    public IReadOnlyList<PaneMaterial>? Materials { get; init; }
}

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

    internal static PressReply Index(IReadOnlyList<(string Row, SessionOutputs Outputs)> made, CopyRead read)
    {
        var stamp = $"artifacts/{made.Max(m => m.Outputs.ArtifactVersion)}";
        // One session keeps the order of its turns. What several made side by side goes by when it was made.
        var several = made.Count == 1 ? null : made.SelectMany(m => Enumerable.Range(0, m.Outputs.Count).Select(i => (m.Row, Made: m.Outputs[i]))).OrderByDescending(m => m.Made.Seq).ToArray();
        var count = several?.Length ?? made[0].Outputs.Count;
        if (read.Offset < 0 || read.Offset > count || read.Stamp is not null && read.Stamp != stamp)
            return PressReply.Denied("inspect.staleIndex");
        var end = (int)Math.Min(count, read.Offset + 50);
        List<PaneArtifact> items = [];
        for (var i = (int)read.Offset; i < end; i++)
        {
            var (row, a) = several?[i] ?? (made[0].Row, made[0].Outputs[i]);
            // A report and the words handed back belong to their whole turn.
            var source = a.Act is { } act ? $"{row}/act/{act.Run}/{act.Turn}/{act.Id}" : $"{row}/turn/{a.Turn}";
            items.Add(new(a.Seq, a.Turn, a.At, a.Kind, source, a.Text is null ? null : Passage.Head(a.Text, 140),
                a.Path, a.Line, a.Kept, a.NotKept));
        }
        return new(Index: new([], [], items, end < count ? end : null, stamp));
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
        var page = Passage.Head(text[(int)offset..], 65536);
        var end = offset + page.Length;
        return new(Reply: new(Page: new(Text: page, Next: end < text.Length ? end : null)));
    }
}
