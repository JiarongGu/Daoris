using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record SessionArtifact(long Seq, int Turn, DateTimeOffset At, string Kind, string? Text = null,
    string? Path = null, int? Line = null, string? Kept = null, string? NotKept = null, string? Blob = null, ActId? Act = null);

/// <summary>Fold the session record, including output outside the model's current window.
/// A report replaces the previous plan or that turn's patch. A tool proposal alone produces nothing, and a
/// failed act leaves its words but no file: what it meant to read or write did not happen as it asked.</summary>
public sealed class SessionOutputs
{
    // Append in chronological order, page from the end. A late result can belong to an earlier turn.
    readonly SortedList<(int Turn, long Seq, int Order), SessionArtifact> outputs = [];
    readonly Dictionary<int, long> patches = [];
    readonly Dictionary<long, SessionArtifact> results = [];
    readonly Dictionary<(string Path, long? Seq), DateTimeOffset> reads = [];
    public IReadOnlyList<PlanStep> Steps { get; private set; } = [];
    public long PlanVersion { get; private set; }
    public long ArtifactVersion { get; private set; }
    /// <summary>Moves with every new plan or output, so a reader asks again only when there is something to read.</summary>
    public long Version => Math.Max(ArtifactVersion, PlanVersion);
    public int Count => outputs.Count;
    public SessionArtifact this[int offset] => outputs.GetValueAtIndex(Count - offset - 1);
    public SessionArtifact? Result(long seq) => results.GetValueOrDefault(seq);
    public DateTimeOffset? ReadAt(string path, long? seq) => reads.TryGetValue((path, seq), out var at) ? at : null;

    void Add(SessionArtifact item, int order = 0)
    {
        ArtifactVersion = item.Seq;
        outputs.Add((item.Turn, item.Seq, order), item);
        if (item.Path is null) results.Add(item.Seq, item);
        else if (item.Kind == "read") reads[(item.Path, null)] = reads[(item.Path, item.Seq)] = item.At;
    }

    // What the act did decides, not the class it was judged by: a shell command may only read. A removed file is no output.
    static string? Kind(SessionFact.ActIntended act) => act.About?.Does switch
    {
        Deed.Read => "read",
        Deed.Write or Deed.Edit or Deed.Move => "output",
        null or Deed.Other => act.Class switch { ActClass.Read => "read", ActClass.Write => "output", _ => null },
        _ => null,
    };

    public void Observe(SessionFact fact, Session? before, Session after, long seq, DateTimeOffset at)
    {
        switch (fact)
        {
            case SessionFact.Reported report:
                if (report.Steps is not null) (Steps, PlanVersion) = (report.Steps, seq);
                if (report.Patch is { } patch)
                {
                    if (patches.Remove(report.Turn, out var prior))
                    {
                        outputs.Remove((report.Turn, prior, 0));
                        results.Remove(prior);
                        ArtifactVersion = seq;
                    }
                    if (patch.Length != 0)
                    {
                        patches.Add(report.Turn, seq);
                        Add(new(seq, report.Turn, at, "patch", patch));
                    }
                }
                break;
            case SessionFact.ActEnded { End: ActEnd.Done or ActEnd.Failed } end:
                var result = end.Result;
                if (result.Kept is not null || result.NotKept is not null || result.Text.Length != 0)
                    Add(new(seq, end.Act.Turn, at, "result", result.Text, Kept: result.Kept, NotKept: result.NotKept, Blob: result.Blob, Act: end.Act));
                if (end.End == ActEnd.Done && before?.Open.GetValueOrDefault(end.Act)?.Intent is { Files: { } files } intent && Kind(intent) is { } kind)
                    for (var i = files.Count - 1; i >= 0; i--)
                        Add(new(seq, end.Act.Turn, at, kind, Path: files[i].To ?? files[i].Path, Line: files[i].Line, Act: end.Act), files.Count - i);
                break;
            case SessionFact.Entered { Entry.Kind: Entry.Said } when before?.Result is { } reply && after.Result is null:
                Add(new(seq, after.Turn, at, "handBack", reply));
                break;
            case SessionFact.Closed { Result: { } words }:
                Add(new(seq, after.Turn, at, "handBack", words));
                break;
        }
    }
}
